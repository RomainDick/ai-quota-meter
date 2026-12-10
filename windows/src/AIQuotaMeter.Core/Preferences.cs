using System.Text.Json;
using System.Text.Json.Nodes;

namespace AIQuotaMeter.Core;

public sealed class Preferences
{
    private readonly string path;
    private readonly Lock gate = new();
    private readonly JsonObject values;

    public Preferences(string path)
    {
        this.path = path;
        values = Load(path);
    }

    public bool GetBool(string key, bool fallback = false)
    {
        lock (gate) return values[key] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : fallback;
    }

    public double GetDouble(string key, double fallback = 0)
    {
        lock (gate) return Json.Number(values[key]) ?? fallback;
    }

    public int GetInt(string key) => (int)GetDouble(key);

    public string? GetString(string key)
    {
        lock (gate) return Json.String(values[key]);
    }

    public bool Contains(string key)
    {
        lock (gate) return values.ContainsKey(key);
    }

    public void Set(string key, bool value) => Store(key, JsonValue.Create(value));

    public void Set(string key, double value) => Store(key, JsonValue.Create(value));

    public void Set(string key, string value) => Store(key, JsonValue.Create(value));

    public IReadOnlyList<string> Keys(string prefix)
    {
        lock (gate) return values.Select(pair => pair.Key).Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToList();
    }

    public void RemoveAll(IEnumerable<string> keys)
    {
        lock (gate)
        {
            var removed = keys.Count(key => values.Remove(key));
            if (removed > 0) Save();
        }
    }

    public void Remove(string key)
    {
        lock (gate)
        {
            if (values.Remove(key)) Save();
        }
    }

    private void Store(string key, JsonNode node)
    {
        lock (gate)
        {
            values[key] = node;
            Save();
        }
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, values.ToJsonString());
        File.Move(temporary, path, true);
    }

    private static JsonObject Load(string path)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }
}
