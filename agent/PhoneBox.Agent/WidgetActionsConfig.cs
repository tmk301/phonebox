using System.Text.Json.Serialization;

namespace PhoneBox.Agent;

/// <summary>Optional touch and mouse gestures configured on any widget card.</summary>
public sealed class WidgetActionsConfig
{
    public WidgetActionConfig? Tap { get; set; }
    public WidgetActionConfig? DoubleTap { get; set; }
    public WidgetActionConfig? Hold { get; set; }
    public WidgetActionConfig? SwipeUp { get; set; }
    public WidgetActionConfig? SwipeDown { get; set; }
    public WidgetActionConfig? SwipeLeft { get; set; }
    public WidgetActionConfig? SwipeRight { get; set; }

    /// <summary>When true, gestures trigger across the entire card even over inner buttons, sliders, and lists.</summary>
    [JsonConverter(typeof(OptionalTrueJsonConverter))]
    public bool? CaptureControls { get; set; }

    /// <summary>When true, draws a subtle corner action indicator on the widget card.</summary>
    [JsonConverter(typeof(OptionalTrueJsonConverter))]
    public bool? Badge { get; set; }

    [JsonIgnore]
    public bool IsEmpty => Tap is null && DoubleTap is null && Hold is null
        && SwipeUp is null && SwipeDown is null && SwipeLeft is null && SwipeRight is null;

    internal WidgetActionsConfig? Normalized(Func<string, string>? mapPageId = null)
    {
        Tap = Tap?.Normalized(mapPageId);
        DoubleTap = DoubleTap?.Normalized(mapPageId);
        Hold = Hold?.Normalized(mapPageId);
        SwipeUp = SwipeUp?.Normalized(mapPageId);
        SwipeDown = SwipeDown?.Normalized(mapPageId);
        SwipeLeft = SwipeLeft?.Normalized(mapPageId);
        SwipeRight = SwipeRight?.Normalized(mapPageId);
        if (IsEmpty) return null;
        if (CaptureControls != true) CaptureControls = null;
        if (Badge != true) Badge = null;
        return this;
    }

    public WidgetActionsConfig Clone() => new()
    {
        Tap = Tap?.Clone(),
        DoubleTap = DoubleTap?.Clone(),
        Hold = Hold?.Clone(),
        SwipeUp = SwipeUp?.Clone(),
        SwipeDown = SwipeDown?.Clone(),
        SwipeLeft = SwipeLeft?.Clone(),
        SwipeRight = SwipeRight?.Clone(),
        CaptureControls = CaptureControls,
        Badge = Badge,
    };
}

/// <summary>One task triggered by a widget gesture (tap, double-tap, long press, or swipe).</summary>
public sealed class WidgetActionConfig
{
    public string Kind { get; set; } = "";
    public string? Target { get; set; }
    [JsonConverter(typeof(OptionalTrueJsonConverter))]
    public bool? Hold { get; set; }
    public string? Text { get; set; }

    public static readonly string[] Kinds =
    [
        "goto", "expand", "overview", "pause-pages", "processes",
        "shortcut", "open-url",
        "media-toggle", "media-next", "media-prev", "media-session-next", "media-session-prev",
        "volume-mute", "volume-up", "volume-down",
        "aod", "torch", "refresh",
    ];

    public static readonly string[] SpecialPages = ["@home", "@next", "@prev", "@back"];

    internal WidgetActionConfig? Normalized(Func<string, string>? mapPageId = null)
    {
        var kind = (Kind ?? "").Trim().ToLowerInvariant();
        if (!Kinds.Contains(kind, StringComparer.Ordinal)) return null;

        switch (kind)
        {
            case "goto":
            {
                var target = (Target ?? "").Trim();
                if (target.Length == 0) target = "@home";
                else if (!SpecialPages.Contains(target, StringComparer.Ordinal) && mapPageId is not null)
                    target = mapPageId(target);
                if (target.Length > 80) target = target[..80];
                return new WidgetActionConfig { Kind = kind, Target = target };
            }
            case "shortcut":
            {
                var target = (Target ?? "").Trim();
                if (target.Length == 0 || target.Length > 80) return null;
                return new WidgetActionConfig
                {
                    Kind = kind,
                    Target = target,
                    Hold = Hold == true ? true : null,
                };
            }
            case "open-url":
            {
                var url = NormalizeHttpUrl(Text);
                return url is null ? null : new WidgetActionConfig { Kind = kind, Text = url };
            }
            case "processes":
            {
                var target = string.Equals(Target?.Trim(), "mem", StringComparison.OrdinalIgnoreCase) ? "mem" : "cpu";
                return new WidgetActionConfig { Kind = kind, Target = target };
            }
            default:
                return new WidgetActionConfig { Kind = kind };
        }
    }

    internal static string? NormalizeHttpUrl(string? raw)
    {
        var s = (raw ?? "").Trim();
        if (s.Length == 0 || s.Length > 2048) return null;
        if (s.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch))) return null;
        string candidate;
        var sep = s.IndexOf("://", StringComparison.Ordinal);
        if (sep >= 0)
        {
            var scheme = s[..sep].ToLowerInvariant();
            if (scheme is not ("http" or "https")) return null;
            candidate = scheme + s[sep..];
        }
        else
        {
            // Reject schemes without // such as javascript:, data:, mailto:, file:
            var colon = s.IndexOf(':');
            var slash = s.IndexOf('/');
            if (colon > 0 && (slash < 0 || colon < slash))
            {
                var prefix = s[..colon];
                // Allow host:port (digits after colon) only when prefix looks like a host
                var after = s[(colon + 1)..];
                var portEnd = after.IndexOfAny(['/', '?', '#']);
                var portPart = portEnd < 0 ? after : after[..portEnd];
                if (portPart.Length == 0 || !portPart.All(char.IsAsciiDigit)) return null;
            }
            candidate = "https://" + s;
        }
        if (candidate.Length > 2048) return null;
        return Uri.TryCreate(candidate, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && !string.IsNullOrWhiteSpace(uri.Host)
            ? candidate
            : null;
    }

    public WidgetActionConfig Clone() => (WidgetActionConfig)MemberwiseClone();
}
