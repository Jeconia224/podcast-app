
namespace Podcast.Models
{
    public class PlaybackState
    {
        public int Id { get; set; }

        public required string EpisodeUrl { get; set; }      
        public required string PodcastFeedUrl { get; set; }  

        public int PlaybackPosition { get; set; }
        public DateTime LastUpdated { get; set; } = DateTime.UtcNow;
    }
}