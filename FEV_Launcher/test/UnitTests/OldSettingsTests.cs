using System.IO;
using System.Text.Json.Nodes;
using FuruToolLauncher.Core;

// File xuất từ các bản cũ phải luôn nhập được: mỗi file trong test\SettingsSamples được nhập, lưu, đọc lại rồi so với nội dung file
internal static partial class Program
{
    private static void OldSettingsTests(string work)
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "SettingsSamples"))) d = d.Parent;
        string[] files = d is null ? [] : Directory.GetFiles(Path.Combine(d.FullName, "SettingsSamples"), "*.json");
        Check($"settings samples of old versions are found ({files.Length})", files.Length >= 4);

        foreach (string file in files)
        {
            string name = Path.GetFileName(file), user = Path.Combine(work, "old-settings", Path.GetFileNameWithoutExtension(file), "user.json");
            try
            {
                UserSettings current = UserSettings.Load(user);
                (_, bool saved) = SettingsTransfer.Apply(current, SettingsTransfer.ReadFile(current, file), Path.GetDirectoryName(user)!);
                string lost = Differences(JsonNode.Parse(File.ReadAllText(file))!.AsObject(), UserSettings.Load(user));
                Check($"{name} is imported with nothing lost{lost}", saved && lost.Length == 0);
            }
            catch (Exception ex)
            {
                Check($"{name} is imported: {ex.Message}", false);
            }
        }
    }

    /// <summary>Tên các mục sau khi nhập không còn giống trong file; mục không có trong file thì phải là mặc định.</summary>
    private static string Differences(JsonObject file, UserSettings settings)
    {
        JsonObject source = file["settings"]!.AsObject();
        var wrong = new List<string>();
        void Same(string item, string? expected, string? actual)
        {
            if (expected != actual) wrong.Add($"{item}: {expected} -> {actual}");
        }

        Same("hotkey", (string?)source["hotkey"] ?? Hotkey.Default.ToString(), settings.Hotkey.ToString());
        Same("defaultTabId", (string?)source["defaultTabId"], settings.DefaultTabId);
        Same("animations", $"{(bool?)source["animations"] ?? true}", $"{settings.Animations}");

        static string Tool(string? id, string? toolName, string? path, string? icon, bool folder) => $"{id}|{toolName}|{path}|{icon}|{folder}";
        IEnumerable<string> expected = (source["favoriteGroups"]?.AsArray() ?? []).Select(g => $"{(string?)g!["name"]}: " + string.Join(", ",
            g["tools"]!.AsArray().Select(t => Tool((string?)t!["id"], (string?)t["name"], (string?)t["path"], (string?)t["icon"], (bool?)t["isFolder"] ?? false))));
        IEnumerable<string> actual = settings.Favorites.Groups.Select(g => $"{g.Name}: " + string.Join(", ",
            g.Items.Select(t => Tool(t.Id, t.Name, t.Path, t.Icon, t.IsFolder))));
        if (source["favoriteGroups"] is not null) Same("favoriteGroups", string.Join("; ", expected), string.Join("; ", actual));

        static string Keys(IEnumerable<(string Id, string? Key)> keys) => string.Join(", ", keys.OrderBy(k => k.Id, StringComparer.Ordinal).Select(k => $"{k.Id}={k.Key}"));
        Same("toolHotkeys", Keys((source["toolHotkeys"]?.AsObject() ?? []).Select(p => (p.Key, (string?)p.Value))),
            Keys(settings.ToolKeys.Select(p => (p.Key, (string?)p.Value.ToString()))));

        if (source["appearance"] is JsonObject look)
        {
            JsonObject now = System.Text.Json.JsonSerializer.SerializeToNode(Appearance.From(settings.Appearance, Appearance.Default).ToDoc(), JsonFile.Options)!.AsObject();
            // Mục đã bỏ (độ đậm nền, nút) không còn trong now nên không so
            foreach ((string item, JsonNode? value) in look)
                if (now.TryGetPropertyValue(item, out JsonNode? kept)) Same($"appearance.{item}", value?.ToString(), kept?.ToString());
        }
        else Same("appearance", null, settings.Appearance?.ToString());

        foreach ((string icon, _) in file["icons"]?.AsObject() ?? [])
            if (!File.Exists(Path.Combine(settings.IconFolder, icon))) wrong.Add($"icon {icon}");

        return wrong.Count == 0 ? "" : " (" + string.Join("; ", wrong) + ")";
    }
}
