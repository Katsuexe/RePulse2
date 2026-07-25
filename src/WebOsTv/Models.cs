using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WebOsTv
{
    public class Application
    {
        [JsonExtensionData]
        public Dictionary<string, object> Data { get; set; } = new Dictionary<string, object>();

        [JsonIgnore]
        public string Id
        {
            get
            {
                if (Data.TryGetValue("id", out var val))
                {
                    if (val is JsonElement element)
                    {
                        return element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : element.ToString();
                    }
                    return val?.ToString() ?? string.Empty;
                }
                return string.Empty;
            }
            set => Data["id"] = value;
        }

        [JsonIgnore]
        public string Title
        {
            get
            {
                if (Data.TryGetValue("title", out var val))
                {
                    if (val is JsonElement element)
                    {
                        return element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : element.ToString();
                    }
                    return val?.ToString() ?? string.Empty;
                }
                return string.Empty;
            }
            set => Data["title"] = value;
        }

        public Application() { }

        public Application(Dictionary<string, object> data)
        {
            Data = data ?? new Dictionary<string, object>();
        }

        public override string ToString()
        {
            return $"<Application '{Title}'>";
        }
    }

    public class InputSource
    {
        [JsonExtensionData]
        public Dictionary<string, object> Data { get; set; } = new Dictionary<string, object>();

        [JsonIgnore]
        public string Id
        {
            get
            {
                if (Data.TryGetValue("id", out var val))
                {
                    if (val is JsonElement element)
                    {
                        return element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : element.ToString();
                    }
                    return val?.ToString() ?? string.Empty;
                }
                return string.Empty;
            }
            set => Data["id"] = value;
        }

        [JsonIgnore]
        public string Label
        {
            get
            {
                if (Data.TryGetValue("label", out var val))
                {
                    if (val is JsonElement element)
                    {
                        return element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : element.ToString();
                    }
                    return val?.ToString() ?? string.Empty;
                }
                return string.Empty;
            }
            set => Data["label"] = value;
        }

        public InputSource() { }

        public InputSource(Dictionary<string, object> data)
        {
            Data = data ?? new Dictionary<string, object>();
        }

        public override string ToString()
        {
            return $"<InputSource '{Label}'>";
        }
    }

    public class AudioOutputSource
    {
        public string Data { get; set; } = string.Empty;

        public AudioOutputSource() { }

        public AudioOutputSource(string data)
        {
            Data = data;
        }

        public override string ToString()
        {
            return $"<AudioOutputSource '{Data}'>";
        }
    }
}
