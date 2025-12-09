document.addEventListener('DOMContentLoaded', () => {

    /* ============================================================
       CONSTANTS & REFERENCES
    ============================================================ */
    const podcastsDiv = document.getElementById('podcasts');
    const podcastsSection = document.getElementById('podcasts-section');
    const continueSection = document.getElementById('continue-section');
    const episodesSection = document.getElementById('episodes-section');
    const episodeListDiv = document.getElementById('episode-list');

    // NEW: Reference for the Continue Listening row
    const continueRowDiv = document.getElementById('continue-row');

    const backButton = document.getElementById('back-button');
    const searchInput = document.getElementById('search-input');
    const searchButton = document.getElementById('search-button');
    const viewPlaylistButton = document.getElementById('view-playlist-button');
    const apiBaseUrl = window.location.origin;

    // --- Playlist & Share Modal ---
    const shareButton = document.getElementById("share-playlist-button");
    const shareModal = document.getElementById("share-modal");
    const closeModalBtn = document.getElementById("close-modal-button");
    const exportButton = document.getElementById("export-button");
    const importButton = document.getElementById("import-submit-button");
    const importInput = document.getElementById("import-input");
    const shareOutput = document.getElementById("share-link-output");

    let currentlyPlayingAudio = null;

    /* ============================================================
       PODCAST FEEDS
    ============================================================ */
    const defaultPodcasts = [
        "https://feeds.simplecast.com/wgl4xEgL",
        "https://syntax.fm/rss",
        "https://feeds.megaphone.fm/stuffyoushouldknow",
        "https://shoptalkshow.com/feed/podcast/",
        "https://feeds.npr.org/510289/podcast.xml",
        "https://feeds.simplecast.com/54nAGcIl"
    ];

    const trendingFeeds = [
        "https://feeds.npr.org/510310/podcast.xml",
        "https://feeds.megaphone.fm/stuffyoushouldknow",
        "https://feeds.simplecast.com/tOjNXec5",
        "https://feeds.megaphone.fm/verge",
        "https://feeds.simplecast.com/54nAGcIl"
    ];

    const techFeeds = [
        "https://syntax.fm/rss",
        "https://feeds.megaphone.fm/verge",
        "https://shoptalkshow.com/feed/podcast/",
        "https://feeds.simplecast.com/AIpodcast"
    ];

    const lifestyleFeeds = [
        "https://feeds.simplecast.com/4C5OeYOd",
        "https://feeds.megaphone.fm/WWO3519750118",
        "https://feeds.megaphone.fm/WWO8082127165",
        "https://feeds.simplecast.com/54nAGcIl"
    ];

    /* ============================================================
       GEOLOCATION & LOCALIZED LOADING (SIMPLIFIED)
    ============================================================ */

    function getLocationAndLoadPodcasts() {
        // FIX: Skipping Geolocation due to CORS issues. Loading default feeds immediately.
        console.warn("Skipping Geolocation due to CORS issues. Loading default podcasts.");
        loadAndDisplayPodcasts(defaultPodcasts);
    }

    /* ============================================================
       PLAYBACK STATE & THROTTLING LOGIC
    ============================================================ */

    // Helper to limit how often we hit the server
    function throttle(func, limit) {
        let lastFunc;
        let lastRan;
        return function () {
            const context = this;
            const args = arguments;
            if (!lastRan) {
                func.apply(context, args);
                lastRan = Date.now();
            } else {
                clearTimeout(lastFunc);
                lastFunc = setTimeout(function () {
                    if ((Date.now() - lastRan) >= limit) {
                        func.apply(context, args);
                        lastRan = Date.now();
                    }
                }, limit - (Date.now() - lastRan));
            }
        }
    }

    // Core function to save the playback position to the database
    async function savePlaybackState(episodeUrl, podcastFeedUrl, position) {
        const state = {
            episodeUrl: episodeUrl,
            podcastFeedUrl: podcastFeedUrl, // NEW: Required for Continue Listening section
            playbackPosition: Math.floor(position)
        };

        try {
            await fetch(`${apiBaseUrl}/api/podcast/playbackstate`, {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify(state)
            });
        } catch (e) {
            console.error("Failed to save playback state:", e);
        }
    }

    // Throttled function for the 'timeupdate' event
    const throttledSaveState = throttle(savePlaybackState, 5000); // Save every 5 seconds


    /* ============================================================
       SAFE FEED PARSER
    ============================================================ */
    async function safeParseFeed(feedUrl) {
        try {
            const res = await fetch(`${apiBaseUrl}/api/podcast/parse?url=${encodeURIComponent(feedUrl)}`);
            if (!res.ok) return null;
            const data = await res.json();
            // Store the feed URL in the data object 
            data.feedUrl = feedUrl;
            return data.error ? null : data;
        } catch (e) {
            console.error("Parsing failed for URL:", feedUrl, e);
            return null;
        }
    }

    /* ============================================================
       COMPONENT BUILDERS
    ============================================================ */

    // 1. Podcast Card Builder (Main View)
    function buildPodcastCard(podcast) {
        // Ensure we use the best available source for FeedUrl
        const feedUrl = podcast.feedUrl || podcast.url;

        const artwork = podcast.podcastArtwork || podcast.artwork || "default-image.jpg";
        const card = document.createElement("div");
        card.className = "podcast-card";

        card.innerHTML = `
            <div class="card-image-wrapper">
                <img src="${artwork}" alt="${podcast.podcastTitle}" />
                <button class="add-to-playlist-icon"
                    data-title="${podcast.podcastTitle || podcast.title}"
                    data-author="${podcast.podcastAuthor || podcast.author}"
                    data-art="${artwork}"
                    data-feed-url="${feedUrl}">
                    ➕
                </button>
            </div>
            <div class="podcast-card-info">
                <h3>${podcast.podcastTitle || podcast.title}</h3>
                <p>${podcast.podcastAuthor || podcast.author}</p>
            </div>
        `;

        card.addEventListener("click", async (e) => {
            if (e.target.closest(".add-to-playlist-icon")) return;

            // Display Loading State
            episodeListDiv.innerHTML = '<div class="loading">Loading episodes...</div>';

            // Navigation: Hide Home, Show Episodes
            podcastsSection.classList.add("hidden");
            if (continueSection) continueSection.classList.add("hidden");
            episodesSection.classList.remove("hidden");
            backButton.classList.remove("hidden");

            // CRITICAL FIX: Always fetch full data/episodes using the feedUrl
            const fullPodcastData = await safeParseFeed(feedUrl);

            if (fullPodcastData && fullPodcastData.episodes) {
                displayEpisodes(fullPodcastData.episodes, feedUrl); // Pass the feedUrl
            } else {
                episodeListDiv.innerHTML = '<div class="error">Could not load episodes. Please try searching again later.</div>';
            }
        });

        return card;
    }

    // 2. Playlist Item Card Builder (My Playlist View)
    function displayPlaylistItemCard(item) {
        if (!podcastsDiv) return;

        const card = document.createElement('div');
        card.className = 'podcast-card playlist-card';

        const title = item.title || 'Untitled';
        const artwork = item.artwork || 'default-image.jpg';

        card.innerHTML = `
            <div class="card-image-wrapper">
                <img src="${artwork}" alt="${title}">
                <button class="play-button playlist-play-button">▶</button>
            </div>
            <div class="podcast-card-info">
                <h3>${title}</h3>
                <p>${item.author || 'Saved Show'}</p>
            </div>
            <audio controls class="playlist-audio hidden">
                <source src="${apiBaseUrl}/api/podcast/stream?audioUrl=${encodeURIComponent(item.feedUrl)}" type="audio/mpeg">
            </audio>
        `;

        const playButton = card.querySelector('.playlist-play-button');
        const audioEl = card.querySelector('.playlist-audio');

        if (playButton && audioEl) {
            playButton.addEventListener('click', (e) => {
                e.stopPropagation();

                if (currentlyPlayingAudio && currentlyPlayingAudio !== audioEl) {
                    currentlyPlayingAudio.pause();
                }

                if (audioEl.paused) {
                    audioEl.play();
                    playButton.textContent = '⏸';
                } else {
                    audioEl.pause();
                    playButton.textContent = '▶';
                }
                currentlyPlayingAudio = audioEl;
            });
        }

        podcastsDiv.appendChild(card);
    }

    /* ============================================================
       DISPLAY & LOADING LOGIC
    ============================================================ */
    async function loadSection(title, feedUrls, containerId) {
        const container = document.getElementById(containerId);
        if (!container) return;
        container.innerHTML = `<div class="shimmer-card"></div><div class="shimmer-card"></div>`;
        const results = await Promise.all(feedUrls.map(safeParseFeed));
        container.innerHTML = "";
        results.forEach(result => {
            if (result) container.appendChild(buildPodcastCard(result));
        });
    }

    async function loadAndDisplayPodcasts(feedUrls) {
        podcastsDiv.innerHTML = `<div class="shimmer-card"></div><div class="shimmer-card"></div>`;
        const results = await Promise.all(feedUrls.map(safeParseFeed));
        podcastsDiv.innerHTML = "";
        results.forEach(result => {
            if (result) podcastsDiv.appendChild(buildPodcastCard(result));
        });
    }

    // NEW FUNCTION: Loads the Continue Listening section based on saved states
    async function loadContinueListeningSection() {
        if (!continueRowDiv || !continueSection) return;

        try {
            // 1. Fetch all saved playback states
            const res = await fetch(`${apiBaseUrl}/api/podcast/playbackstate/all`);
            if (!res.ok) throw new Error('Failed to fetch playback states.');

            const states = await res.json();

            if (!states || states.length === 0) {
                continueSection.classList.add("hidden");
                return;
            }

            continueSection.classList.remove("hidden");
            continueRowDiv.innerHTML = '<div class="loading">Loading saved podcasts...</div>';

            // 2. Extract unique podcast feed URLs
            const uniqueFeedUrls = [...new Set(states.map(s => s.podcastFeedUrl))].filter(url => url);

            // 3. Parse the full podcast feed for each unique URL
            const podcastPromises = uniqueFeedUrls.map(safeParseFeed);
            const podcasts = (await Promise.all(podcastPromises)).filter(p => p !== null);

            continueRowDiv.innerHTML = "";

            // 4. Build and display the cards
            podcasts.forEach(podcast => {
                continueRowDiv.appendChild(buildPodcastCard(podcast));
            });

        } catch (error) {
            console.error("Error loading Continue Listening section:", error);
            continueSection.classList.add("hidden");
        }
    }


    // displayEpisodes function now takes the parent feedUrl
    function displayEpisodes(episodes, podcastFeedUrl) {
        episodeListDiv.innerHTML = "";
        if (!episodes?.length) {
            episodeListDiv.innerHTML = "<div class='empty'>No episodes found. This may be due to an issue with the podcast feed itself.</div>";
            return;
        }

        episodes.forEach(ep => {
            const artwork = ep.podcastArtwork || ep.artwork || "default-image.jpg";
            const audioUrl = ep.audioUrl; // This is the unique identifier for the episode

            const div = document.createElement("div");
            div.className = "episode";

            let desc = ep.description || "";
            if (desc.length > 150) desc = desc.slice(0, 150) + "...";

            div.innerHTML = `
                <h4>${ep.title}</h4>
                <p class="episode-description">${desc}</p>
                ${audioUrl ? `
                    <audio controls class="episode-audio" data-episode-url="${audioUrl}">
                        <source src="${apiBaseUrl}/api/podcast/stream?audioUrl=${encodeURIComponent(audioUrl)}">
                    </audio>
                    <div class="episode-actions">
                        <button class="save-later-btn pill-btn" data-title="${ep.title}" data-author="${ep.podcastAuthor}" data-art="${artwork}">⭐ Save</button>
                        <button class="playlist-add-btn pill-btn pill-outline" 
                            data-title="${ep.title}" 
                            data-author="${ep.podcastAuthor}" 
                            data-art="${artwork}" 
                            data-feed-url="${audioUrl}">
                            ➕ Playlist
                        </button>
                    </div>
                ` : `<div>No audio available</div>`}
            `;

            const audioEl = div.querySelector('.episode-audio');
            if (audioEl) {
                // 1. Load saved position when audio metadata is ready
                audioEl.addEventListener('loadedmetadata', async () => {
                    const res = await fetch(`${apiBaseUrl}/api/podcast/playbackstate?url=${encodeURIComponent(audioUrl)}`);
                    if (res.ok) {
                        const data = await res.json();
                        if (data.playbackPosition > 5) { // Only resume if saved position is > 5 seconds
                            // Start 3 seconds before the saved position for context
                            audioEl.currentTime = data.playbackPosition - 3;
                        }
                    }
                });

                // 2. Save position every 5 seconds while playing
                audioEl.addEventListener('timeupdate', () => {
                    if (audioEl.currentTime > 5) { // Only start tracking if the user has listened for a few seconds
                        throttledSaveState(audioUrl, podcastFeedUrl, audioEl.currentTime);
                    }
                });

                // 3. Save final position on pause or stop
                audioEl.addEventListener('pause', () => {
                    savePlaybackState(audioUrl, podcastFeedUrl, audioEl.currentTime);
                });
            }

            episodeListDiv.appendChild(div);
        });
    }

    /* ============================================================
       SEARCH
    ============================================================ */
    async function searchPodcasts() {
        const term = searchInput.value.trim();
        if (!term) return getLocationAndLoadPodcasts();

        podcastsDiv.innerHTML = '<div class="loading">Searching...</div>';

        podcastsSection.classList.remove("hidden");
        episodesSection.classList.add("hidden");

        const res = await fetch(`${apiBaseUrl}/api/podcast/search?term=${encodeURIComponent(term)}`);
        if (!res.ok) {
            podcastsDiv.innerHTML = "<div class='error'>Search failed</div>";
            return;
        }

        const podcasts = await res.json();
        podcastsDiv.innerHTML = "";

        if (podcasts.length === 0) {
            podcastsDiv.innerHTML = "<div class='empty'>No search results found.</div>";
            return;
        }

        podcasts.forEach(p => {
            podcastsDiv.appendChild(buildPodcastCard({
                podcastTitle: p.title,
                podcastAuthor: p.author,
                podcastArtwork: p.artwork,
                feedUrl: p.url, // Use 'url' from search as the feedUrl for parsing
                episodes: []
            }));
        });
    }

    /* ============================================================
       EVENT LISTENERS
    ============================================================ */

    // 1. Search
    if (searchButton) searchButton.addEventListener("click", searchPodcasts);
    if (searchInput) {
        searchInput.addEventListener("keypress", e => {
            if (e.key === "Enter") searchPodcasts();
        });
    }

    // 2. Back Button
    if (backButton) {
        backButton.addEventListener("click", () => {
            podcastsSection.classList.remove("hidden");
            if (continueSection) continueSection.classList.remove("hidden");
            episodesSection.classList.add("hidden");
            backButton.classList.add("hidden");

            // Re-run the continue section load to ensure up-to-date card display
            loadContinueListeningSection();
        });
    }

    // 3. View Playlist
    if (viewPlaylistButton) {
        viewPlaylistButton.addEventListener("click", async () => {
            // UI Switch
            podcastsSection.classList.remove("hidden");
            if (continueSection) continueSection.classList.add("hidden");
            episodesSection.classList.add("hidden");
            backButton.classList.add("hidden");

            podcastsDiv.innerHTML = '<div class="loading">Loading Playlist...</div>';

            try {
                const response = await fetch(`${apiBaseUrl}/api/podcast/playlist`);
                if (response.ok) {
                    const playlist = await response.json();
                    podcastsDiv.innerHTML = "";

                    if (playlist.length === 0) {
                        podcastsDiv.innerHTML = '<div class="empty">Your playlist is empty.</div>';
                    } else {
                        playlist.forEach(item => {
                            displayPlaylistItemCard(item);
                        });
                    }
                }
            } catch (error) {
                console.error("Error loading playlist", error);
                podcastsDiv.innerHTML = '<div class="error">Could not load playlist.</div>';
            }
        });
    }

    // 4. Global Click Handler (Save/Add)
    document.addEventListener("click", async (e) => {
        // Add to Playlist
        if (e.target.classList.contains("playlist-add-btn") || e.target.closest(".add-to-playlist-icon")) {
            const btn = e.target.closest(".add-to-playlist-icon") || e.target;
            const item = {
                title: btn.dataset.title,
                author: btn.dataset.author,
                artwork: btn.dataset.art,
                feedUrl: btn.dataset.feedUrl
            };

            if (!item.feedUrl) {
                alert("Cannot save: Missing audio URL.");
                return;
            }

            await fetch(`${apiBaseUrl}/api/podcast/playlist`, {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify(item)
            });
            alert("Added to playlist!");
        }

        // Save For Later (Local Storage)
        if (e.target.classList.contains("save-later-btn")) {
            let saved = JSON.parse(localStorage.getItem("savedForLater") || "[]");
            const item = {
                title: e.target.dataset.title,
                author: e.target.dataset.author,
                artwork: e.target.dataset.art
            };
            saved = saved.filter(x => x.title !== item.title);
            saved.unshift(item);
            localStorage.setItem("savedForLater", JSON.stringify(saved));
            alert("Saved for later!");
        }
    });

    // 5. Share Modal Events
    if (shareButton) shareButton.addEventListener("click", () => shareModal.classList.add("show"));
    if (closeModalBtn) closeModalBtn.addEventListener("click", () => shareModal.classList.remove("show"));

    if (exportButton) {
        exportButton.addEventListener("click", async () => {
            const res = await fetch(`${apiBaseUrl}/api/podcast/playlist/export`);
            if (res.ok) {
                const data = await res.json();
                const shareLink = `${window.location.origin}/?playlist=${data.encodedData}`;
                shareOutput.textContent = shareLink;
            } else {
                shareOutput.textContent = "Error fetching playlist.";
            }
        });
    }

    if (importButton) {
        importButton.addEventListener("click", async () => {
            const url = importInput.value.trim();
            if (!url) return;

            try {
                const urlObj = new URL(url);
                const encodedData = urlObj.searchParams.get('playlist');
                if (!encodedData) throw new Error("Link is invalid or missing playlist data.");

                const response = await fetch(`${apiBaseUrl}/api/podcast/playlist/import`, {
                    method: "POST",
                    headers: { "Content-Type": "application/json" },
                    body: JSON.stringify(encodedData)
                });

                if (response.ok) {
                    alert("Playlist imported successfully!");
                    shareModal.classList.remove("show");
                    viewPlaylistButton.click();
                } else {
                    const error = await response.json();
                    throw new Error(error.error || "Import failed on the server.");
                }
            } catch (error) {
                alert("Import failed: " + error.message);
            }
        });
    }

    /* ============================================================
       DEEP LINK CHECK & INITIAL LOAD
    ============================================================ */
    function checkDeepLink() {
        const urlParams = new URLSearchParams(window.location.search);
        const encodedData = urlParams.get('playlist');
        if (encodedData && shareModal && importInput) {
            shareModal.classList.add("show");
            importInput.value = window.location.href;
        }
    }

    // Start App
    getLocationAndLoadPodcasts();
    loadSection("Trending Now", trendingFeeds, "trending-row");
    loadSection("Tech & Innovation", techFeeds, "tech-row");
    loadSection("Lifestyle & Culture", lifestyleFeeds, "lifestyle-row");
    loadContinueListeningSection(); // <-- NEW: Load the continue section
    checkDeepLink();
});