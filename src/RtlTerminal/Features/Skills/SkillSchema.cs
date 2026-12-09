using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RtlTerminal.Skills;

// Deliberately limited local JSON Schema interpreter. Only bundled, reviewed
// contracts are interpreted. Downloaded schemas are integrity-checked data only.
internal static class SkillSchema
{
    internal static void Validate(JsonElement value, string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"RtlTerminal.Features.Skills.Schemas.{name}.schema.json")!;
        using var doc = JsonDocument.Parse(stream);
        Validate(value, doc.RootElement, doc.RootElement, "$", 0);
    }
    private static void Validate(JsonElement value, JsonElement schema, JsonElement root, string path, int depth)
    {
        if (depth > 64) throw new InvalidDataException("Schema depth limit.");
        void Fail() => throw new InvalidDataException("Catalog structure is invalid at " + path);
        if (schema.TryGetProperty("$ref", out var reference))
        {
            var pointer = reference.GetString()!;
            if (!pointer.StartsWith("#/", StringComparison.Ordinal)) Fail();
            var target = root;
            foreach (var key in pointer[2..].Split('/')) target = target.GetProperty(key.Replace("~1", "/").Replace("~0", "~"));
            Validate(value, target, root, path, depth + 1);
        }
        if (schema.TryGetProperty("anyOf", out var any))
        {
            var valid = false;
            foreach (var candidate in any.EnumerateArray())
                try { Validate(value, candidate, root, path, depth + 1); valid = true; break; } catch (InvalidDataException) { }
            if (!valid) Fail();
        }
        static bool Type(JsonElement v, string t) => t switch
        {
            "object" => v.ValueKind == JsonValueKind.Object, "array" => v.ValueKind == JsonValueKind.Array,
            "string" => v.ValueKind == JsonValueKind.String, "null" => v.ValueKind == JsonValueKind.Null,
            "boolean" => v.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "integer" => v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out _), "number" => v.ValueKind == JsonValueKind.Number,
            _ => false
        };
        if (schema.TryGetProperty("type", out var type) && !(type.ValueKind == JsonValueKind.Array
            ? type.EnumerateArray().Any(t => Type(value, t.GetString()!)) : Type(value, type.GetString()!))) Fail();
        if (schema.TryGetProperty("const", out var constant) && !JsonElement.DeepEquals(value, constant)) Fail();
        if (schema.TryGetProperty("enum", out var choices) && !choices.EnumerateArray().Any(c => JsonElement.DeepEquals(value, c))) Fail();
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (schema.TryGetProperty("required", out var required)) foreach (var key in required.EnumerateArray()) if (!value.TryGetProperty(key.GetString()!, out _)) Fail();
            schema.TryGetProperty("properties", out var props);
            var known = new HashSet<string>(StringComparer.Ordinal);
            if (props.ValueKind == JsonValueKind.Object) foreach (var p in props.EnumerateObject())
            { known.Add(p.Name); if (value.TryGetProperty(p.Name, out var v)) Validate(v, p.Value, root, path + "." + p.Name, depth + 1); }
            if (schema.TryGetProperty("additionalProperties", out var extra) && extra.ValueKind == JsonValueKind.False && value.EnumerateObject().Any(p => !known.Contains(p.Name))) Fail();
        }
        if (value.ValueKind == JsonValueKind.Array)
        {
            var values = value.EnumerateArray().ToArray();
            if (schema.TryGetProperty("minItems", out var min) && values.Length < min.GetInt32() || schema.TryGetProperty("maxItems", out var max) && values.Length > max.GetInt32()) Fail();
            if (schema.TryGetProperty("uniqueItems", out var unique) && unique.GetBoolean())
                for (var i = 0; i < values.Length; i++) for (var j = 0; j < i; j++) if (JsonElement.DeepEquals(values[i], values[j])) Fail();
            if (schema.TryGetProperty("items", out var items)) foreach (var item in values) Validate(item, items, root, path + "[]", depth + 1);
        }
        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()!;
            if (schema.TryGetProperty("minLength", out var min) && text.Length < min.GetInt32() || schema.TryGetProperty("maxLength", out var max) && text.Length > max.GetInt32()) Fail();
            if (schema.TryGetProperty("pattern", out var pattern) && !Regex.IsMatch(text, pattern.GetString()!, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))) Fail();
            if (schema.TryGetProperty("format", out var format))
            {
                var valid = format.GetString() switch
                {
                    "uri" => Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == "https" && string.IsNullOrEmpty(uri.UserInfo),
                    "date" => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                    "date-time" => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out _), _ => false
                };
                if (!valid) Fail();
            }
        }
        if (value.ValueKind == JsonValueKind.Number)
        {
            var number = value.GetDouble();
            if (schema.TryGetProperty("minimum", out var min) && number < min.GetDouble() || schema.TryGetProperty("maximum", out var max) && number > max.GetDouble()) Fail();
        }
    }
}
