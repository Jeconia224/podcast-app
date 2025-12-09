using Microsoft.AspNetCore.Mvc;
using Podcast.Models;
﻿using Podcast.Services;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Podcast.Controllers
﻿{
﻿    [ApiController]
﻿    [Route("api/[controller]")]
﻿    public class PodcastController : ControllerBase
﻿    {
﻿        private readonly IPodcastService _podcastService;
﻿
﻿        public PodcastController(IPodcastService podcastService)
﻿        {
﻿            _podcastService = podcastService;
﻿        }

        // parse the url obtain through search﻿
﻿        [HttpGet("parse")]
        public async Task<IActionResult> ParsePodcast([FromQuery] string url)
        {
            return await _podcastService.ParsePodcast(url);
        }


        // search string
﻿        [HttpGet("search")]
﻿        public async Task<IActionResult> SearchPodcasts([FromQuery] string term)
﻿        {
﻿            return await _podcastService.SearchPodcastsAsync(term);
﻿        }

        // Search podcast popular by country
        [HttpGet("popular-by-country")]
        public async Task<IActionResult> LoadPopularByCountry([FromQuery] string countryCode)
        {
            if (string.IsNullOrWhiteSpace(countryCode))
            {
                countryCode = "US"; // Fallback
            }

            return await _podcastService.LoadPopularByCountryAsync(countryCode);
        }

        // allow to read the podcast as a stream﻿
        [HttpGet("stream")]
﻿        public async Task<IActionResult> StreamPodcast([FromQuery] string audioUrl)
﻿        {
﻿            return await _podcastService.StreamPodcastAsync(audioUrl);
﻿        }

        // Add items to the list

        [HttpPost("playlist")]
        public async Task<IActionResult> AddToPlaylist([FromBody] Playlist podcast)
        {
            return await _podcastService.AddToPlaylistAsync(podcast);
        }


        // Read items from the playlist
        [HttpGet("playlist")]
        public async Task<IActionResult> GetPlaylist()
        {
            return await _podcastService.GetPlaylistAsync();
        }

        // Export the playlist of user

        [HttpGet("playlist/export")]
        public async Task<IActionResult> ExportPlaylist()
        {
            return await _podcastService.ExportPlaylistAsync();
        }

        // New Endpoint: POST /api/podcast/playbackstate
        [HttpPost("playbackstate")]
        public async Task<IActionResult> SavePlaybackState([FromBody] PlaybackState state)
        {
            return await _podcastService.SavePlaybackStateAsync(state);
        }

        // New Endpoint: GET /api/podcast/playbackstate?url=...
        [HttpGet("playbackstate")]
        public async Task<IActionResult> GetPlaybackState(string url)
        {
            return await _podcastService.GetPlaybackStateAsync(url);
        }

        [HttpGet("playbackstate/all")]
        public async Task<IActionResult> GetAllPlaybackStates()
        {
            return await _podcastService.GetAllPlaybackStatesAsync();
        }

        [HttpPost("playlist/import")]
        public async Task<IActionResult> ImportPlaylist([FromBody] string encodedData)
        {
            if (string.IsNullOrWhiteSpace(encodedData))
            {
                return BadRequest(new { error = "Missing encoded playlist data." });
            }

            try
            {
                //  Decode the Base64 string back into JSON
                var bytes = Convert.FromBase64String(encodedData);
                var jsonString = Encoding.UTF8.GetString(bytes);

                //  Deserialize the JSON string into a list of Playlist objects
                var playlist = JsonSerializer.Deserialize<List<Playlist>>(jsonString);

                //  Call the import service to save the items
                return await _podcastService.ImportPlaylistAsync(playlist);
            }
            catch (FormatException)
            {
                return BadRequest(new { error = "Invalid Base64 format." });
            }
            catch (Exception ex)
            {
                return new ObjectResult(new { error = $"Error processing import data: {ex.Message}" }) { StatusCode = 500 };
            }
        }


    }
﻿}
﻿