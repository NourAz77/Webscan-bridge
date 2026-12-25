using System.Text.Json;
using System.Text.Json.Nodes;

namespace WebScanBridge.Common;

internal static class UserSettings
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static void Set(string key, JsonNode? value)
    {
        Directory.CreateDirectory(AppPaths.UserData);

        var root = Load();
        if (root[BridgeOptions.Section] is not JsonObject bridge)
        {
            bridge = new JsonObject();
            root[BridgeOptions.Section] = bridge;
        }

        bridge[key] = value;
        File.WriteAllText(AppPaths.UserSettingsFile, root.ToJsonString(Indented));
    }

    private static JsonObject Load()
    {
        try
        {
            if (File.Exists(AppPaths.UserSettingsFile) &&
                JsonNode.Parse(File.ReadAllText(AppPaths.UserSettingsFile)) is JsonObject existing)
            {
                return existing;
            }
        }
        catch (JsonException)
        {
        }

        return new JsonObject();
    }
}
