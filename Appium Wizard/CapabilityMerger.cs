using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Appium_Wizard
{
    internal static class CapabilityMerger
    {
        private const string BuiltInCapabilities = @"{""appium:webDriverAgentUrl"":""http://localhost:webDriverAgentProxyPort""}";

        /// <summary>
        /// Combines the built-in, typed and ticked capabilities into one JSON object, so that each key appears only once.
        /// Typed values override built-in ones, and ticked options override typed ones.
        /// Returns false when the typed text is not valid JSON; json then holds the result without it.
        /// </summary>
        public static bool TryMerge(string typedText, IEnumerable<string> tickedCapabilities,
                                    out string json, out List<string> overriddenKeys, out string error)
        {
            overriddenKeys = new List<string>();
            error = string.Empty;

            var typed = new JsonObject();
            string text = typedText.Trim();
            if (text.Length > 0)
            {
                // The surrounding braces are optional
                if (!text.StartsWith("{"))
                {
                    text = "{" + text + "}";
                }
                try
                {
                    typed = Parse(text);
                }
                catch (Exception exception) when (exception is JsonException || exception is ArgumentException)
                {
                    error = exception.Message;
                }
            }

            JsonObject merged = Parse(BuiltInCapabilities);
            foreach (var capability in typed)
            {
                merged[capability.Key] = capability.Value?.DeepClone();
            }
            foreach (string ticked in tickedCapabilities)
            {
                foreach (var capability in Parse("{" + ticked + "}"))
                {
                    if (typed.TryGetPropertyValue(capability.Key, out JsonNode? typedValue) && !JsonNode.DeepEquals(typedValue, capability.Value))
                    {
                        overriddenKeys.Add(capability.Key);
                    }
                    merged[capability.Key] = capability.Value?.DeepClone();
                }
            }

            json = merged.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            return error.Length == 0;
        }

        private static JsonObject Parse(string text)
        {
            var result = (JsonObject)JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true })!;
            _ = result.Count; // duplicate keys are only reported once the object is read
            return result;
        }
    }
}
