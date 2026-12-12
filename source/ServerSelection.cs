using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal sealed class PublicServer
    {
        internal string Id, PlaceId, City;
        internal int Playing, Capacity;
        internal int OpenSlots { get { return Capacity - Playing; } }
        internal string Link { get { return "roblox://experiences/start?placeId=" + PlaceId + "&gameInstanceId=" + Id; } }
        public override string ToString()
        {
            return (String.IsNullOrEmpty(City) ? "" : City + " · ") +
                (Capacity > 0 ? Playing + "/" + Capacity : L10n.T("人数待确认")) + " · " + Id;
        }
    }

    internal sealed class PublicServerPage
    {
        internal List<PublicServer> Servers = new List<PublicServer>();
        internal string Next;
    }

    internal sealed class PublicServerScan
    {
        internal List<PublicServer> Servers;
        internal bool UsesSystemProxy;
        internal bool OfficialListAvailable = true;
        internal string RouteLabel { get { return UsesSystemProxy ? "Windows 代理" : "系统网络"; } }
    }

    // Public endpoint / pagination adapted from SERVERHOP (MIT). See ServerHop-MIT.txt.
    internal sealed class ServerSelectionService
    {
        internal static readonly string[] RegionCodes = { "", "SG", "JP", "MY", "ID", "IN", "AU", "US", "GB", "DE", "FR", "NL", "BR" };

        internal static string Place(string input)
        {
            string normalized;
            if (!GameAddress.TryNativeLink((input ?? "").Trim(), out normalized)) throw new ArgumentException("请输入游戏 ID 或不含私服访问码的普通游戏链接。");
            var uri = new Uri(normalized);
            if (uri.Query.IndexOf('&') >= 0) throw new ArgumentException("公开服务器优选不能用于私服或固定服务器链接。");
            return uri.Query.Substring("?placeId=".Length);
        }

        internal static PublicServerPage Parse(string json, string place, bool includeFull = false)
        {
            var root = new JavaScriptSerializer { MaxJsonLength = 2097152 }.DeserializeObject(json) as IDictionary<string, object>;
            object raw; if (root == null || !root.TryGetValue("data", out raw) || !(raw is object[])) throw new InvalidDataException("官方服务器列表格式无效。");
            var page = new PublicServerPage();
            foreach (var value in (object[])raw) {
                var row = value as IDictionary<string, object>; Guid id; int playing, capacity;
                if (row == null || !Guid.TryParse(Text(row, "id"), out id) || id == Guid.Empty || !Int32.TryParse(Text(row, "playing"), out playing) || !Int32.TryParse(Text(row, "maxPlayers"), out capacity) || playing < 0 || capacity < 1 || (!includeFull && playing >= capacity)) continue;
                page.Servers.Add(new PublicServer { Id = id.ToString(), PlaceId = place, Playing = playing, Capacity = capacity });
            }
            page.Next = Text(root, "nextPageCursor");
            if (page.Next.Length > 4096) throw new InvalidDataException("分页游标过长。");
            return page;
        }

        private static string Text(IDictionary<string, object> row, string key) { object value; return row.TryGetValue(key, out value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : ""; }

        internal Task<PublicServerScan> SearchAsync(string input, CancellationToken token)
        {
            return SearchAsync(input, token, WebRequest.GetSystemWebProxy);
        }

        internal async Task<PublicServerScan> SearchRegionAsync(string input, string country, CancellationToken token)
        {
            if (String.IsNullOrEmpty(country)) return await SearchAsync(input, token).ConfigureAwait(false);
            if (!RegionCodes.Contains(country)) throw new ArgumentException("请选择有效区服。");
            string place = Place(input);
            var official = ReadOfficialAvailabilityAsync(place, token);
            var indexed = Task.Run(() => ReadRegion(place, country, token), token);
            await Task.WhenAll(official, indexed).ConfigureAwait(false);
            var scan = indexed.Result;
            scan.OfficialListAvailable = official.Result != null;
            scan.Servers = MergeRegion(official.Result ?? new List<PublicServer>(), scan.Servers);
            return scan;
        }

        private static async Task<List<PublicServer>> ReadOfficialAvailabilityAsync(string place, CancellationToken token)
        {
            try {
                var scan = await SearchAsync(place, token, WebRequest.GetSystemWebProxy, true).ConfigureAwait(false);
                return scan.Servers;
            }
            catch (IOException) { token.ThrowIfCancellationRequested(); return null; }
        }

        private static PublicServerScan ReadRegion(string place, string country, CancellationToken token)
        {
            string baseUrl = "https://apis.rovalra.com/v1/servers/region?place_id=" + place + "&limit=100&country=" + country;
            var proxy = ResolveProxy(new Uri(baseUrl), WebRequest.GetSystemWebProxy());
            var servers = new List<PublicServer>();
            int cursor = 0;
            for (int page = 0; page < 3; page++)
            {
                token.ThrowIfCancellationRequested();
                var request = ClientNetwork.Request(cursor == 0 ? baseUrl : baseUrl + "&cursor=" + cursor.ToString(CultureInfo.InvariantCulture));
                request.Proxy = proxy;
                IDictionary<string, object> document;
                try {
                    document = new JavaScriptSerializer().DeserializeObject(ClientNetwork.Text(request, token, 262144)) as IDictionary<string, object>;
                } catch (WebException error) {
                    if (error.Response != null) error.Response.Dispose();
                    throw new IOException("RoValra 地区索引暂不可用。", error);
                }
                object rows;
                if (document == null || Text(document, "status") != "success" ||
                    Text(document, "disabled").Equals("True", StringComparison.OrdinalIgnoreCase) ||
                    Text(document, "place_id") != place || !document.TryGetValue("servers", out rows) || !(rows is object[]))
                    throw new IOException("RoValra 地区索引暂不可用。");
                foreach (var row in ((object[])rows).OfType<IDictionary<string, object>>())
                {
                    Guid id;
                    if (Text(row, "region_code") != country || !Guid.TryParse(Text(row, "server_id"), out id) || id == Guid.Empty) continue;
                    string city = Text(row, "city").Trim();
                    servers.Add(new PublicServer { Id = id.ToString(), PlaceId = place, City = city.Length <= 80 ? city : "" });
                }
                int next;
                if (!Int32.TryParse(Text(document, "next_cursor"), NumberStyles.None, CultureInfo.InvariantCulture, out next) || next <= cursor) break;
                cursor = next;
            }
            return new PublicServerScan { Servers = servers, UsesSystemProxy = proxy != null };
        }

        internal static List<PublicServer> MergeRegion(IEnumerable<PublicServer> official, IEnumerable<PublicServer> indexed)
        {
            var available = official.ToDictionary(server => server.Id, StringComparer.Ordinal);
            var included = new HashSet<string>(StringComparer.Ordinal);
            var regional = new List<PublicServer>();
            foreach (var entry in indexed)
            {
                if (!included.Add(entry.Id)) continue;
                PublicServer server;
                if (!available.TryGetValue(entry.Id, out server)) regional.Add(entry);
                else if (server.OpenSlots > 0) regional.Add(new PublicServer {
                    Id = entry.Id, PlaceId = entry.PlaceId, City = entry.City, Playing = server.Playing, Capacity = server.Capacity
                });
            }
            return regional.OrderByDescending(server => server.OpenSlots).ToList();
        }

        internal static async Task<PublicServerScan> SearchAsync(string input, CancellationToken token, Func<IWebProxy> systemProxy)
        {
            return await SearchAsync(input, token, systemProxy, false).ConfigureAwait(false);
        }

        private static async Task<PublicServerScan> SearchAsync(string input, CancellationToken token, Func<IWebProxy> systemProxy, bool includeFull)
        {
            string place = Place(input);
            string address = "https://games.roblox.com/v1/games/" + place + "/servers/Public?sortOrder=Asc&limit=100&excludeFullGames=" + (includeFull ? "false" : "true");
            var proxy = await Task.Run(() => ResolveProxy(new Uri(address), systemProxy()), token).ConfigureAwait(false);
            var servers = await CollectAsync(token, async delegate(string cursor, CancellationToken ct) {
                string url = String.IsNullOrEmpty(cursor) ? address : address + "&cursor=" + Uri.EscapeDataString(cursor);
                for (int attempt = 0; ; attempt++) {
                    ct.ThrowIfCancellationRequested();
                    try {
                        var request = ClientNetwork.Request(url);
                        request.Proxy = proxy;
                        string body = await Task.Run(() => ClientNetwork.Text(request, ct, 2097152), ct).ConfigureAwait(false);
                        return Parse(body, place, includeFull);
                    }
                    catch (WebException ex) {
                        var response = ex.Response as HttpWebResponse; int code = response == null ? 0 : (int)response.StatusCode;
                        if (response != null) response.Dispose();
                        ct.ThrowIfCancellationRequested();
                        if (proxy != null && (code == 407 || code == 502 || code == 503 || code == 504 || code == 0))
                            throw new IOException("无法通过 Windows 代理查询，请检查加速器或系统代理。", ex);
                        if ((code != 429 && code < 500) || attempt >= 2) throw new IOException(code == 429 ? "Roblox 查询限流，请稍后重试。" : "无法读取官方服务器列表。", ex);
                    }
                    await Task.Delay(1000 * (attempt + 1), ct).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
            return new PublicServerScan { Servers = servers, UsesSystemProxy = proxy != null };
        }

        internal static IWebProxy ResolveProxy(Uri target, IWebProxy systemProxy)
        {
            Uri endpoint = systemProxy == null ? null : systemProxy.GetProxy(target);
            if (endpoint == null || endpoint == target) return null;
            if (endpoint.Scheme != Uri.UriSchemeHttp || endpoint.UserInfo.Length != 0)
                throw new InvalidOperationException("当前 Windows 代理未提供可用的 HTTP 代理地址。");
            return new WebProxy(endpoint) { Credentials = systemProxy.Credentials };
        }

        internal static async Task<List<PublicServer>> CollectAsync(CancellationToken token, Func<string, CancellationToken, Task<PublicServerPage>> fetch)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal); var cursors = new HashSet<string>(StringComparer.Ordinal); var result = new List<PublicServer>(); string cursor = "";
            for (int page = 0; page < 3; page++) {
                token.ThrowIfCancellationRequested();
                if (!cursors.Add(cursor)) break;
                var response = await fetch(cursor, token).ConfigureAwait(false); token.ThrowIfCancellationRequested();
                foreach (var server in response.Servers) if (seen.Add(server.Id)) result.Add(server);
                cursor = response.Next; if (String.IsNullOrEmpty(cursor)) break;
                if (page < 2) await Task.Delay(250, token).ConfigureAwait(false);
            }
            return result.OrderByDescending(server => server.OpenSlots).ThenBy(server => server.Id, StringComparer.Ordinal).ToList();
        }
    }
}
