
using Microsoft.EntityFrameworkCore;
using Podcast.Models; 

namespace Podcast.Data
{
    // This section is concerned with database manipulation
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        //represents the 'Playlist' table in the database
        public DbSet<Playlist> Playlist { get; set; }

        // Add the new DbSet
        public DbSet<PlaybackState> PlaybackStates { get; set; }
    }
}