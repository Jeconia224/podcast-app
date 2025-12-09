// Services/IPodcastService.cs

using Microsoft.AspNetCore.Mvc;
using Podcast.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Podcast.Services
{
    public interface IPodcastService
    {
        // CORE FUNCTIONALITY
        Task<IActionResult> ParsePodcast(string url);
        Task<IActionResult> SearchPodcastsAsync(string term);
        Task<IActionResult> LoadPopularByCountryAsync(string countryCode);
        Task<IActionResult> StreamPodcastAsync(string audioUrl);

        // PLAYLIST FUNCTIONALITY
        Task<IActionResult> AddToPlaylistAsync(Playlist podcast);
        Task<IActionResult> GetPlaylistAsync();
        Task<IActionResult> ExportPlaylistAsync();
        Task<IActionResult> ImportPlaylistAsync(List<Playlist> incomingPlaylist);

        // PLAYBACK STATE FUNCTIONALITY
        Task<IActionResult> SavePlaybackStateAsync(PlaybackState state);
        Task<IActionResult> GetPlaybackStateAsync(string episodeUrl);
        Task<IActionResult> GetAllPlaybackStatesAsync();
    }
}