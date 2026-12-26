using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace RainStrap
{
    internal sealed class CommunityMod
    {
        internal string Name, Author, Category, Description, Page, Download;
        internal long GameBananaId;
    }

    internal sealed class CommunityModsPage
    {
        internal CommunityMod[] Records;
        internal bool HasMore;
    }

    internal static class CommunityModCatalog
    {
        internal const string GameBanana = "https://gamebanana.com/games/2879";
        internal const string Kliko = "https://github.com/klikos-modloader/marketplace";
        private const string Api = "https://gamebanana.com/apiv11";
        private const string Index = "https://raw.githubusercontent.com/klikos-modloader/marketplace/main/index.json";

        internal static CommunityModsPage Read(bool kliko, string search, int category, int sort, int page, CancellationToken token)
        {
            if (kliko) {
                var records = Rows(ReadJson(Index, token)).Select(ReadKliko).Where(mod => mod != null);
                if (search.Length > 0) records = records.Where(mod => (mod.Name + " " + mod.Author + " " + mod.Description)
                    .IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0);
                if (sort == 1) records = records.OrderBy(mod => mod.Name, StringComparer.OrdinalIgnoreCase);
                var batch = records.Skip((page - 1) * 15).Take(16).ToArray();
                return new CommunityModsPage { Records = batch.Take(15).ToArray(), HasMore = batch.Length > 15 };
            }

            string url = search.Length > 0
                ? Api + "/Util/Search/Results?_sSearchString=" + Uri.EscapeDataString(search) + "&_idGameRow=2879&_sModelName=Mod&_nPage=" + page
                : Api + "/Mod/Index?_nPage=" + page + "&_nPerpage=15&_aFilters%5BGeneric_Game%5D=2879" +
                    (category > 0 ? "&_aFilters%5BGeneric_Category%5D=" + category : "") +
                    (sort == 1 ? "&_sSort=Generic_Newest" : sort == 2 ? "&_sSort=Generic_LatestModified" : "");
            var root = ReadJson(url, token) as IDictionary<string, object>;
            var all = Rows(Get(root, "_aRecords")).ToArray();
            var metadata = Get(root, "_aMetadata") as IDictionary<string, object>;
            return new CommunityModsPage {
                Records = all.Select(ReadBanana).Where(mod => mod != null).ToArray(),
                HasMore = all.Length != 0 && !Equals(Get(metadata, "_bIsComplete"), true) &&
                    (Number(metadata, "_nRecordCount") == 0 || page * 15 < Number(metadata, "_nRecordCount"))
            };
        }

        internal static string[] ZipFiles(CommunityMod mod, CancellationToken token)
        {
            if (mod.Download != null) return new[] { mod.Download };
            var root = ReadJson(Api + "/Mod/" + mod.GameBananaId + "/ProfilePage", token) as IDictionary<string, object>;
            if (Number(Get(root, "_aGame") as IDictionary<string, object>, "_idRow") != 2879) return new string[0];
            return Rows(Get(root, "_aFiles")).Where(file => Text(file, "_sFile", 200).EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                .Select(file => Number(file, "_idRow")).Where(id => id > 0).Select(id => "https://gamebanana.com/dl/" + id).ToArray();
        }

        private static CommunityMod ReadBanana(IDictionary<string, object> row)
        {
            long id = Number(row, "_idRow");
            if (id <= 0 || !Equals(Get(row, "_sModelName"), "Mod")) return null;
            var category = Get(row, "_aRootCategory") as IDictionary<string, object>;
            string name = Text(row, "_sName", 120);
            if (name.Length == 0) return null;
            return new CommunityMod {
                GameBananaId = id, Name = name, Page = "https://gamebanana.com/mods/" + id,
                Author = Text(Get(row, "_aSubmitter") as IDictionary<string, object>, "_sName", 48),
                Category = Text(category, "_sName", 42), Description = Text(row, "_sDescription", 190)
            };
        }

        private static CommunityMod ReadKliko(IDictionary<string, object> row)
        {
            var id = Text(row, "id", 100);
            if (!Regex.IsMatch(id, "^[a-zA-Z0-9_-]{1,80}$")) return null;
            string name = Text(row, "name", 120);
            if (name.Length == 0) return null;
            return new CommunityMod {
                Name = name, Author = Text(row, "author", 48), Description = Text(row, "description", 190),
                Category = "Kliko’s Mods", Page = Kliko + "/tree/main/mods",
                Download = "https://raw.githubusercontent.com/klikos-modloader/marketplace/main/mods/" + id + ".zip"
            };
        }

        private static object ReadJson(string url, CancellationToken token)
        {
            return new JavaScriptSerializer { MaxJsonLength = 2097152, RecursionLimit = 36 }
                .DeserializeObject(ClientNetwork.Text(url, token, 2097152));
        }

        private static IEnumerable<IDictionary<string, object>> Rows(object value)
        {
            return (value as object[] ?? new object[0]).OfType<IDictionary<string, object>>();
        }

        private static object Get(IDictionary<string, object> row, string key)
        {
            object value;
            return row != null && row.TryGetValue(key, out value) ? value : null;
        }

        private static long Number(IDictionary<string, object> row, string key)
        {
            long value;
            return Int64.TryParse(Convert.ToString(Get(row, key), CultureInfo.InvariantCulture), out value) ? value : 0;
        }

        private static string Text(IDictionary<string, object> row, string key, int limit)
        {
            var value = Regex.Replace(Get(row, key) as string ?? "", @"\s+", " ").Trim();
            return value.Length <= limit ? value : value.Substring(0, limit) + "…";
        }
    }
}
