using System.Text.Json;
using System.Text.RegularExpressions;

namespace AI.Enterprise.Toolbox;

internal static class ToolArguments
{
    // Validate the object/string schema subset used by this registry. Unsupported types fail closed.
    public static bool IsValid(JsonElement value, JsonElement schema)
    {
        switch (schema.GetProperty("type").GetString())
        {
            case "object":
                if (value.ValueKind != JsonValueKind.Object) return false;
                var properties = schema.GetProperty("properties");
                if (schema.TryGetProperty("required", out var required) &&
                    required.EnumerateArray().Any(name => !value.TryGetProperty(name.GetString()!, out _))) return false;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in value.EnumerateObject())
                    if (!seen.Add(property.Name) || !properties.TryGetProperty(property.Name, out var propertySchema) ||
                        !IsValid(property.Value, propertySchema)) return false;
                return true;
            case "string":
                if (value.ValueKind != JsonValueKind.String) return false;
                var text = value.GetString()!;
                return (!schema.TryGetProperty("minLength", out var min) || text.Length >= min.GetInt32()) &&
                    (!schema.TryGetProperty("maxLength", out var max) || text.Length <= max.GetInt32()) &&
                    (!schema.TryGetProperty("pattern", out var pattern) ||
                        Regex.IsMatch(text, pattern.GetString()!, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)));
            default:
                return false;
        }
    }
}
