using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.ServiceModel.Syndication;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Web;
using System.Xml;
using System.Xml.Linq;
using Podcast.Data;
using Podcast.Models;

namespace Podcast.Services
{
    public class PodcastService : IPodcastService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IMemoryCache _cache;
        private readonly IConfiguration _configuration;
        private readonly ApplicationDbContext _context;
        private readonly string _apiKey;
        private readonly string _apiSecret;
        private readonly string _userAgent;

        public PodcastService(
            IHttpClientFactory httpClientFactory,
            IMemoryCache cache,
            IConfiguration configuration,
            ApplicationDbContext context)
        {
            _httpClientFactory = httpClientFactory;
            _cache = cache;
            _configuration = configuration;
            _context = context;

            // Try to get credentials from Environment Variables first (for Render/Production)
            _apiKey = Environment.GetEnvironmentVariable("PODCASTINDEX_API_KEY")
                     ?? configuration["PodcastIndex:ApiKey"]
                     ?? throw new InvalidOperationException("PodcastIndex API Key not configured");

            _apiSecret = Environment.GetEnvironmentVariable("PODCASTINDEX_API_SECRET")
                        ?? configuration["PodcastIndex:ApiSecret"]
                        ?? throw new InvalidOperationException("PodcastIndex API Secret not configured");

            _userAgent = Environment.GetEnvironmentVariable("PODCASTINDEX_USER_AGENT")
                        ?? configuration["PodcastIndex:UserAgent"]
                        ?? "Podcast-Player/1.0";
        }

        // 1. PARSE RSS FEED (FIXED: Robust audio URL extraction)
        public async Task<IActionResult> ParsePodcast(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return new BadRequestObjectResult(new { error = "Missing podcast RSS URL." });

            var cacheKey = $"podcast_{url}";
            if (_cache.TryGetValue(cacheKey, out var cachedFeed))
            {
                return new OkObjectResult(cachedFeed);
            }

            try
            {
                var httpClient = _httpClientFactory.CreateClient();
                httpClient.DefaultRequestHeaders.Add("User-Agent", _userAgent);

                var xml = await httpClient.GetStringAsync(url);

                using var stringReader = new System.IO.StringReader(xml);
                using var reader = XmlReader.Create(stringReader);

                var feed = SyndicationFeed.Load(reader);

                if (feed == null)
                    return new BadRequestObjectResult(new { error = "Unable to read RSS feed. Feed structure might be invalid." });

                string podcastArtwork = ExtractItunesImage(feed);

                // Define the Media RSS namespace for robust audio link extraction
                var mediaNs = XNamespace.Get("http://search.yahoo.com/mrss/");

                var episodes = feed.Items.Select(item => {

                    // Attempt 1: Standard Enclosure Link
                    string audioUrl = item.Links.FirstOrDefault(link =>
                        link.RelationshipType == "enclosure" && link.Uri != null)?.Uri?.ToString();

                    // FIX: Attempt 2: Check for media:content tag
                    if (string.IsNullOrEmpty(audioUrl))
                    {
                        audioUrl = item.ElementExtensions
                            .FirstOrDefault(ext => ext.OuterName == "content" && ext.OuterNamespace == mediaNs.NamespaceName)?
                            .GetObject<XElement>()?.Attribute("url")?.Value;
                    }

                    return new
                    {
                        id = item.Id ?? Guid.NewGuid().ToString(),
                        title = item.Title?.Text,
                        audioUrl,
                        description = item.Summary?.Text,
                        publishedDate = item.PublishDate.UtcDateTime,
                        duration = ExtractItunesDuration(item),
                        explicitContent = ExtractItunesExplicit(item),
                        podcastTitle = feed.Title?.Text,
                        podcastAuthor = ExtractItunesAuthor(feed),
                        podcastArtwork = podcastArtwork
                    };
                })
                .Where(ep => !string.IsNullOrEmpty(ep.audioUrl))
                .ToList();

                var podcastData = new
                {
                    podcastTitle = feed.Title?.Text,
                    podcastDescription = feed.Description?.Text,
                    podcastAuthor = ExtractItunesAuthor(feed),
                    podcastArtwork,
                    episodes
                };

                _cache.Set(cacheKey, podcastData, TimeSpan.FromHours(1));
                return new OkObjectResult(podcastData);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error parsing feed {url}: {ex.Message}");
                return new ObjectResult(new { error = "Failed to parse feed." }) { StatusCode = 500 };
            }
        }

        // 2. ADD TO PLAYLIST
        public async Task<IActionResult> AddToPlaylistAsync(Playlist podcast)
        {
            if (string.IsNullOrWhiteSpace(podcast.FeedUrl))
                return new BadRequestObjectResult(new { error = "Feed URL is required." });

            var existing = await _context.Playlist
                .FirstOrDefaultAsync(p => p.FeedUrl == podcast.FeedUrl);

            if (existing != null)
                return new ConflictObjectResult(new { error = "Podcast already exists in the playlist." });

            try
            {
                await _context.Playlist.AddAsync(podcast);
                await _context.SaveChangesAsync();
                return new OkObjectResult(new { message = "Podcast added to playlist successfully." });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"DB Error: {ex.Message}");
                return new ObjectResult(new { error = "Database save failed." }) { StatusCode = 500 };
            }
        }

        // 3. EXPORT PLAYLIST
        public async Task<IActionResult> ExportPlaylistAsync()
        {
            try
            {
                var playlist = await _context.Playlist.ToListAsync();

                if (!playlist.Any())
                {
                    return new BadRequestObjectResult(new { error = "Your playlist is empty." });
                }

                var jsonString = JsonSerializer.Serialize(playlist);
                var bytes = Encoding.UTF8.GetBytes(jsonString);
                var base64String = Convert.ToBase64String(bytes);

                return new OkObjectResult(new { encodedData = base64String });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error exporting playlist: {ex.Message}");
                return new ObjectResult(new { error = "Internal server error during export." }) { StatusCode = 500 };
            }
        }

        // 4. IMPORT PLAYLIST
        public async Task<IActionResult> ImportPlaylistAsync(List<Playlist> incomingPlaylist)
        {
            if (incomingPlaylist == null || !incomingPlaylist.Any())
            {
                return new BadRequestObjectResult(new { error = "No playlist data provided for import." });
            }

            int importedCount = 0;

            var existingUrls = await _context.Playlist
                .Select(p => p.FeedUrl)
                .ToHashSetAsync();

            foreach (var newEpisode in incomingPlaylist)
            {
                if (!string.IsNullOrEmpty(newEpisode.FeedUrl) && !existingUrls.Contains(newEpisode.FeedUrl))
                {
                    await _context.Playlist.AddAsync(newEpisode);
                    importedCount++;
                }
            }

            await _context.SaveChangesAsync();

            return new OkObjectResult(new
            {
                message = $"{importedCount} new episodes imported successfully.",
                count = importedCount
            });
        }

        // 5. GET PLAYLIST
        public async Task<IActionResult> GetPlaylistAsync()
        {
            try
            {
                var playlist = await _context.Playlist.ToListAsync();
                return new OkObjectResult(playlist);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error retrieving playlist: {ex.Message}");
                return new ObjectResult(new { error = "Internal server error while retrieving." }) { StatusCode = 500 };
            }
        }

        // 6. LOAD POPULAR BY COUNTRY (iTunes API)
        public async Task<IActionResult> LoadPopularByCountryAsync(string countryCode)
        {
            string url = $"https://itunes.apple.com/search?term=podcast&entity=podcast&country={countryCode}&limit=30";

            try
            {
                using var client = _httpClientFactory.CreateClient();
                var response = await client.GetAsync(url);

                if (response.IsSuccessStatusCode)
                {
                    var json = await response.Content.ReadAsStringAsync();

                    using var doc = JsonDocument.Parse(json);
                    var results = doc.RootElement.GetProperty("results");

                    var feedUrls = new List<string>();

                    foreach (var result in results.EnumerateArray())
                    {
                        if (result.TryGetProperty("feedUrl", out var feedUrlElement))
                        {
                            feedUrls.Add(feedUrlElement.GetString());
                        }
                    }

                    return new OkObjectResult(new { feedUrls });
                }

                return new ObjectResult(new { error = $"External API failed: {response.ReasonPhrase}" }) { StatusCode = (int)response.StatusCode };
            }
            catch (Exception ex)
            {
                return new ObjectResult(new { error = $"An error occurred fetching localized data: {ex.Message}" }) { StatusCode = 500 };
            }
        }

        // 7. SEARCH (VIA PODCAST INDEX)
        public async Task<IActionResult> SearchPodcastsAsync(string term)
        {
            if (string.IsNullOrWhiteSpace(term))
                return new BadRequestObjectResult(new { error = "Missing search term." });

            var cacheKey = $"search_{term}";
            if (_cache.TryGetValue(cacheKey, out object cachedResult))
                return new OkObjectResult(cachedResult);

            try
            {
                var httpClient = _httpClientFactory.CreateClient();

                // Use the fields we initialized in constructor
                var apiKey = _apiKey?.Trim();
                var apiSecret = _apiSecret?.Trim();
                var userAgent = _userAgent?.Trim();

                if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(apiSecret))
                    return new ObjectResult(new { error = "PodcastIndex API keys not configured." }) { StatusCode = 500 };

                GeneratePodcastIndexHeaders(httpClient, apiKey, apiSecret, userAgent);

                var searchUrl = $"https://api.podcastindex.org/api/1.0/search/byterm?q={HttpUtility.UrlEncode(term)}";
                var response = await httpClient.GetAsync(searchUrl);

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    return new ObjectResult(new { error = $"API Error: {response.StatusCode}", details = errorContent })
                    {
                        StatusCode = (int)response.StatusCode
                    };
                }

                var jsonString = await response.Content.ReadAsStringAsync();

                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var searchResult = JsonSerializer.Deserialize<PodcastIndexSearchResult>(jsonString, options);

                var result = searchResult?.Feeds ?? new List<Feed>();

                _cache.Set(cacheKey, result, TimeSpan.FromHours(1));
                return new OkObjectResult(result);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error during podcast search: " + ex.ToString());
                return new ObjectResult(new { error = $"An error occurred during podcast search: {ex.Message}" }) { StatusCode = 500 };
            }
        }

        // 8. STREAM PROXY
        public Task<IActionResult> StreamPodcastAsync(string audioUrl)
        {
            if (string.IsNullOrWhiteSpace(audioUrl))
            {
                return Task.FromResult<IActionResult>(new BadRequestObjectResult(new { error = "Missing audio URL." }));
            }

            // Redirects the client directly to the audio source.
            return Task.FromResult<IActionResult>(new RedirectResult(audioUrl, permanent: false));
        }

        // 9. NEW: SAVE PLAYBACK STATE
        public async Task<IActionResult> SavePlaybackStateAsync(PlaybackState state)
        {
            if (string.IsNullOrWhiteSpace(state.EpisodeUrl) || string.IsNullOrWhiteSpace(state.PodcastFeedUrl))
                return new BadRequestObjectResult(new { error = "Episode URL and Podcast Feed URL are required." });

            var existingState = await _context.PlaybackStates
                .FirstOrDefaultAsync(p => p.EpisodeUrl == state.EpisodeUrl);


            if (existingState != null)
            {
                // Update existing record
                existingState.PlaybackPosition = state.PlaybackPosition;
                existingState.PodcastFeedUrl = state.PodcastFeedUrl;
                existingState.LastUpdated = DateTime.UtcNow;
            }
            else
            {
                // Create new record
                await _context.PlaybackStates.AddAsync(state);
            }

            try
            {
                await _context.SaveChangesAsync();
                return new OkObjectResult(new { message = "Playback state saved successfully." });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"DB Error saving playback state: {ex.Message}");
                return new ObjectResult(new { error = "Database save failed." }) { StatusCode = 500 };
            }
        }

        // 10. NEW: GET PLAYBACK STATE (for a single episode)
        public async Task<IActionResult> GetPlaybackStateAsync(string episodeUrl)
        {
            if (string.IsNullOrWhiteSpace(episodeUrl))
                return new BadRequestObjectResult(new { error = "Episode URL is required." });

            var state = await _context.PlaybackStates
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.EpisodeUrl == episodeUrl);

            if (state == null)
            {
                return new OkObjectResult(new { playbackPosition = 0 });
            }

            return new OkObjectResult(new { playbackPosition = state.PlaybackPosition });
        }

        // 11. NEW: GET ALL PLAYBACK STATES (for Continue Listening section)
        public async Task<IActionResult> GetAllPlaybackStatesAsync()
        {
            try
            {
                // Get the most recently updated state for each unique podcast show (PodcastFeedUrl)
                var latestStates = await _context.PlaybackStates
                    .Where(p => p.PlaybackPosition > 0) // Only show episodes that were actually started
                    .GroupBy(p => p.PodcastFeedUrl)
                    .Select(g => g.OrderByDescending(p => p.LastUpdated).First())
                    .ToListAsync();

                return new OkObjectResult(latestStates);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"DB Error fetching all playback states: {ex.Message}");
                return new ObjectResult(new { error = "Database retrieval failed." }) { StatusCode = 500 };
            }
        }


        private void GeneratePodcastIndexHeaders(HttpClient httpClient, string apiKey, string apiSecret, string userAgent)
        {
            var apiHeaderTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            var data4Hash = apiKey + apiSecret + apiHeaderTime;

            using var sha1 = SHA1.Create();
            var hashBytes = sha1.ComputeHash(Encoding.UTF8.GetBytes(data4Hash));

            var hashString = string.Concat(hashBytes.Select(b => b.ToString("x2")));

            httpClient.DefaultRequestHeaders.Clear();
            httpClient.DefaultRequestHeaders.Add("User-Agent", userAgent);
            httpClient.DefaultRequestHeaders.Add("X-Auth-Date", apiHeaderTime);
            httpClient.DefaultRequestHeaders.Add("X-Auth-Key", apiKey);
            httpClient.DefaultRequestHeaders.Add("Authorization", hashString);
        }

        private string ExtractItunesImage(SyndicationFeed feed)
        {
            if (feed.ImageUrl != null) return feed.ImageUrl.ToString();

            var itunesNs = "http://www.itunes.com/dtds/podcast-1.0.dtd";
            var image = feed.ElementExtensions
                .FirstOrDefault(e => e.OuterName == "image" && e.OuterNamespace == itunesNs);

            if (image != null) return image.GetObject<XElement>()?.Attribute("href")?.Value ?? "";

            return "";
        }

        private string ExtractItunesDuration(SyndicationItem item)
        {
            var itunesNs = "http://www.itunes.com/dtds/podcast-1.0.dtd";
            var duration = item.ElementExtensions
                .FirstOrDefault(e => e.OuterName == "duration" && e.OuterNamespace == itunesNs);
            return duration?.GetObject<string>() ?? "";
        }

        private string ExtractItunesExplicit(SyndicationItem item)
        {
            var itunesNs = "http://www.itunes.com/dtds/podcast-1.0.dtd";
            var explicitExt = item.ElementExtensions
                .FirstOrDefault(e => e.OuterName == "explicit" && e.OuterNamespace == itunesNs);
            return explicitExt?.GetObject<string>() ?? "";
        }

        private string ExtractItunesAuthor(SyndicationFeed feed)
        {
            var itunesNs = "http://www.itunes.com/dtds/podcast-1.0.dtd";
            var authorExt = feed.ElementExtensions
                .FirstOrDefault(e => e.OuterName == "author" && e.OuterNamespace == itunesNs);

            if (authorExt != null) return authorExt.GetObject<string>();
            if (feed.Authors.Count > 0) return feed.Authors.First().Name ?? "";

            return "";
        }
    }

    // --- HELPER CLASSES FOR JSON DESERIALIZATION ---
    public class PodcastIndexSearchResult
    {
        public List<Feed>? Feeds { get; set; }
    }

    public class Feed
    {
        public string? Url { get; set; }
        public string? Title { get; set; }
        public string? Author { get; set; }
        public string? Artwork { get; set; }
    }
}