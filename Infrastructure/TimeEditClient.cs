using Ical.Net;
using Microsoft.EntityFrameworkCore;

namespace CalendarChanger.Infrastructure
{
    public class TimeEditClient
    {
        private readonly HttpClient _httpClient;
        private readonly CalendarContext _db;
        private readonly ILogger<TimeEditClient> _logger;

        public TimeEditClient(HttpClient httpClient, CalendarContext db, ILogger<TimeEditClient> logger)
        {
            _httpClient = httpClient;
            _db = db;
            _logger = logger;
        }

        public async Task<Calendar> FetchCalendarAsync()
        {
            var urls = await _db.RoosterUrls.Where(r => !r.Hidden).Select(r => r.Url).ToListAsync();
            if (urls.Count == 0)
            {
                _logger.LogInformation("No visible rooster URLs defined; serving an empty calendar.");
                return new Calendar();
            }

            // A TimeEdit link that has expired (410 Gone) or fails for another
            // reason is skipped, so the feed still has the events of the others.
            var calendars = new List<Calendar>();
            var failed = new List<string>();
            foreach (var url in urls)
            {
                try
                {
                    var res = await _httpClient.GetAsync(url);
                    res.EnsureSuccessStatusCode();
                    var content = await res.Content.ReadAsStringAsync();
                    calendars.Add(Calendar.Load(content));
                }
                catch (Exception e)
                {
                    failed.Add(url);
                    _logger.LogWarning("Skipping rooster URL {Url}: {Error}", url, e.Message);
                }
            }

            // When every link fails, an empty calendar would make subscribed
            // apps delete all events, so fail instead and let them keep the last
            // copy they fetched.
            if (calendars.Count == 0)
                throw new InvalidOperationException(
                    $"All {urls.Count} rooster URLs failed; first: {failed.FirstOrDefault()}");

            var merged = new Calendar();
            foreach (var c in calendars)
                merged.Events.AddRange(c.Events);
            return merged;
        }

        public async Task<string?> GetBaseUrlAsync()
        {
            return (await _db.CalendarSettings.FirstOrDefaultAsync())?.BaseUrl;
        }
    }
}