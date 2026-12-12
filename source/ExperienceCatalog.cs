using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;

namespace RainStrap
{
    public sealed class FavoriteExperience
    {
        public long UniverseId { get; set; }
        public long PlaceId { get; set; }
        public string Name { get; set; }

        internal PublicExperience Card()
        {
            return new PublicExperience { UniverseId = UniverseId, PlaceId = PlaceId, Name = Name, Players = -1 };
        }
    }

    internal sealed class PublicExperience
    {
        internal long UniverseId, PlaceId;
        internal int Players;
        internal string Name;
    }

    internal static class ExperienceCatalog
    {
        private const int PopularLimit = 12;
        private const int SearchLimit = 10;
        private static readonly string Session = Guid.NewGuid().ToString("D");

        internal static PublicExperience[] Fetch(string query, CancellationToken token)
        {
            query = (query ?? "").Trim();
            bool popular = String.IsNullOrWhiteSpace(query);
            if (!popular && (query.All(Char.IsDigit) || query.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                query.StartsWith("roblox://", StringComparison.OrdinalIgnoreCase)))
                return FetchPlace(ServerSelectionService.Place(query), token);
            string url = popular
                ? "https://apis.roblox.com/explore-api/v1/get-sorts?sessionId=" + Session
                : "https://apis.roblox.com/search-api/omni-search?searchQuery=" + Uri.EscapeDataString(query) + "&sessionId=" + Session;
            return Parse(ClientNetwork.Text(url, token, 2097152), popular);
        }

        private static PublicExperience[] FetchPlace(string place, CancellationToken token)
        {
            var mapping = ReadObject(ClientNetwork.Text("https://apis.roblox.com/universes/v1/places/" + place + "/universe", token, 65536));
            long universe;
            if (!TryId(mapping, "universeId", out universe)) return new PublicExperience[0];
            var details = ReadObject(ClientNetwork.Text("https://games.roblox.com/v1/games?universeIds=" +
                universe.ToString(CultureInfo.InvariantCulture), token, 262144));
            foreach (var row in Rows(details, "data"))
            {
                long id;
                string name = Text(row, "name").Trim();
                if (!TryId(row, "id", out id) || id != universe || name.Length == 0 || name.Length > 256) continue;
                int players;
                if (!Int32.TryParse(Text(row, "playing"), NumberStyles.None, CultureInfo.InvariantCulture, out players)) players = -1;
                long placeId;
                if (!Int64.TryParse(place, NumberStyles.None, CultureInfo.InvariantCulture, out placeId)) return new PublicExperience[0];
                return new[] { new PublicExperience { UniverseId = universe, PlaceId = placeId, Name = name, Players = players } };
            }
            return new PublicExperience[0];
        }

        internal static PublicExperience[] Parse(string json, bool popular)
        {
            var document = ReadObject(json);
            var groups = Rows(document, popular ? "sorts" : "searchResults");
            var seen = new HashSet<long>();
            var games = new List<PublicExperience>();
            foreach (var group in groups)
            {
                if (popular && Text(group, "sortId") != "top-playing-now") continue;
                if (!popular && Text(group, "contentGroupType") != "Game") continue;
                foreach (var row in Rows(group, popular ? "games" : "contents"))
                {
                    long universe, place;
                    string name = Text(row, "name").Trim();
                    if (name.Length == 0 || name.Length > 256 || Text(row, "isSponsored").Equals("true", StringComparison.OrdinalIgnoreCase) ||
                        !TryId(row, "universeId", out universe) || !TryId(row, "rootPlaceId", out place) || !seen.Add(universe)) continue;
                    int players;
                    if (!Int32.TryParse(Text(row, "playerCount"), NumberStyles.None, CultureInfo.InvariantCulture, out players)) players = -1;
                    games.Add(new PublicExperience { UniverseId = universe, PlaceId = place, Players = players, Name = name });
                    if (games.Count == (popular ? PopularLimit : SearchLimit)) return games.ToArray();
                }
            }
            return games.ToArray();
        }

        internal static Dictionary<long, Uri> FetchIcons(PublicExperience[] games, CancellationToken token)
        {
            var result = new Dictionary<long, Uri>();
            if (games.Length == 0) return result;
            var ids = new HashSet<long>(games.Select(game => game.UniverseId));
            string url = "https://thumbnails.roblox.com/v1/games/icons?universeIds=" +
                String.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture))) + "&size=150x150&format=Png&isCircular=false";
            var document = ReadObject(ClientNetwork.Text(url, token, 131072));
            foreach (var row in Rows(document, "data"))
            {
                long id; Uri image;
                if (Text(row, "state") == "Completed" && TryId(row, "targetId", out id) && ids.Contains(id) &&
                    Uri.TryCreate(Text(row, "imageUrl"), UriKind.Absolute, out image) && PublicRobloxAccounts.IsAvatarAddress(image))
                    result[id] = image;
            }
            return result;
        }

        internal static BitmapSource ReadIcon(Uri image, CancellationToken token)
        {
            if (!PublicRobloxAccounts.IsAvatarAddress(image)) throw new ArgumentException("Roblox 封面地址无效。");
            using (var stream = new MemoryStream(ClientNetwork.Bytes(image.AbsoluteUri, token, 524288)))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 150;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
        }

        internal static bool RequestFailed(Exception error)
        {
            return error is WebException || error is IOException || error is InvalidOperationException ||
                error is ArgumentException || error is NotSupportedException || error is FormatException;
        }

        private static IDictionary<string, object> ReadObject(string json)
        {
            var document = new JavaScriptSerializer { MaxJsonLength = 2097152 }.DeserializeObject(json) as IDictionary<string, object>;
            if (document == null) throw new InvalidDataException("Roblox 游戏列表格式无效。");
            return document;
        }

        private static IEnumerable<IDictionary<string, object>> Rows(IDictionary<string, object> row, string key)
        {
            object raw;
            if (!row.TryGetValue(key, out raw) || !(raw is object[])) return Enumerable.Empty<IDictionary<string, object>>();
            return ((object[])raw).OfType<IDictionary<string, object>>();
        }

        private static string Text(IDictionary<string, object> row, string key)
        {
            object raw;
            return row.TryGetValue(key, out raw) ? Convert.ToString(raw, CultureInfo.InvariantCulture) : "";
        }

        private static bool TryId(IDictionary<string, object> row, string key, out long id)
        {
            return Int64.TryParse(Text(row, key), NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
        }
    }
}
