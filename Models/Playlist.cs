using System.ComponentModel.DataAnnotations;

namespace Podcast.Models
{
    public class Playlist
    {
        public int Id { get; set; }

        public required string FeedUrl { get; set; } 
        public required string Title { get; set; }   
        public required string Author { get; set; }  
        public required string Artwork { get; set; } 
    }
}