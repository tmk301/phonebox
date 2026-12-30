using System.Globalization;
using System.Text.RegularExpressions;
#if WINDOWS
using System.Diagnostics;
using Microsoft.Win32;
#endif

namespace PhoneBox.Agent;

/// <summary>
/// CPU temperature, package power and core clocks from HWiNFO's Registry Gadget (<c>HKCU\Software\HWiNFO64\VSB</c>).
/// Used on Windows when LibreHardwareMonitor's web server and MSI Afterburner are not supplying CPU readings.
/// Works without administrator rights and without HWiNFO's 12-hour Shared Memory timeout.
/// </summary>
internal static partial class HwInfoSensors
{
    internal sealed record Entry(string Sensor, string Label, string Value, string? RawValue = null);
    internal sealed record Reading(double? Temp, double? Power, IReadOnlyList<CpuCoreReading>? Cores);

#if WINDOWS
    private static readonly string[] RegistryPaths = [@"Software\HWiNFO64\VSB", @"Software\HWiNFO32\VSB"];
    private static long _processCheckedAt;
    private static bool _hwInfoRunning;

    private static bool IsHwInfoRunning()
    {
        var now = Environment.TickCount64;
        if (now - _processCheckedAt < 4_000) return _hwInfoRunning;
        _processCheckedAt = now;
        try
        {
            _hwInfoRunning = HasProcess("HWiNFO64") || HasProcess("HWiNFO32");
        }
        catch
        {
            _hwInfoRunning = false;
        }
        return _hwInfoRunning;
    }

    private static bool HasProcess(string name)
    {
        var list = Process.GetProcessesByName(name);
        try { return list.Length > 0; }
        finally { foreach (var p in list) p.Dispose(); }
    }

    /// <summary>The current HWiNFO64/32 Registry Gadget readings, or empty when HWiNFO is not running.</summary>
    public static Reading Read()
    {
        if (!IsHwInfoRunning()) return new(null, null, null);
        foreach (var path in RegistryPaths)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(path, writable: false);
                if (key is null) continue;
                var entries = ReadKey(key);
                if (entries.Count > 0) return Parse(entries);
            }
            catch
            {
                // registry unavailable or racing with HWiNFO update
            }
        }
        return new(null, null, null);
    }

    private static List<Entry> ReadKey(RegistryKey key)
    {
        var indices = new SortedSet<int>();
        foreach (var name in key.GetValueNames())
        {
            if (name.StartsWith("Label", StringComparison.Ordinal) && int.TryParse(name.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out var idx))
                indices.Add(idx);
        }
        var entries = new List<Entry>(indices.Count);
        foreach (var idx in indices)
        {
            var suffix = idx.ToString(CultureInfo.InvariantCulture);
            var label = key.GetValue("Label" + suffix) as string;
            var value = key.GetValue("Value" + suffix) as string;
            if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(value)) continue;
            var sensor = key.GetValue("Sensor" + suffix) as string ?? "";
            var raw = key.GetValue("ValueRaw" + suffix) as string;
            entries.Add(new Entry(sensor, label, value, raw));
        }
        return entries;
    }
#endif

    internal static Reading Parse(IEnumerable<Entry> entries)
    {
        double? bestTemp = null;
        var bestTempRank = 0;
        double? bestPower = null;
        var bestPowerRank = 0;
        var cores = new Dictionary<int, double>();
        var nextCoreFallback = 1;

        foreach (var e in entries)
        {
            var sensor = e.Sensor ?? "";
            var label = e.Label ?? "";
            var value = e.Value ?? "";
            if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(value)) continue;
            if (IsNonCpuSensor(sensor, label)) continue;
            var isCpu = IsCpuSensor(sensor, label);
            if (!isCpu) continue;

            if (TryReadCelsius(value, e.RawValue, out var celsius) && celsius is > 0 and < 150)
            {
                var rank = CpuTempRank(sensor, label);
                if (rank > bestTempRank || (rank == bestTempRank && bestTemp is null))
                {
                    bestTempRank = rank;
                    bestTemp = Math.Round(celsius, 1);
                }
            }
            else if (TryReadWatts(value, e.RawValue, out var watts) && watts is > 0 and < 1000)
            {
                var rank = CpuPowerRank(label);
                if (rank > bestPowerRank || (rank == bestPowerRank && bestPower is null))
                {
                    bestPowerRank = rank;
                    bestPower = Math.Round(watts, 1);
                }
            }
            else if (label.Contains("Clock", StringComparison.OrdinalIgnoreCase)
                && !label.Contains("Bus", StringComparison.OrdinalIgnoreCase)
                && !label.Contains("Ring", StringComparison.OrdinalIgnoreCase)
                && !label.Contains("Uncore", StringComparison.OrdinalIgnoreCase)
                && TryReadMhz(value, e.RawValue, out var mhz) && mhz is >= 100 and <= 12_000)
            {
                var m = CoreNumber().Match(label);
                var num = m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed + 1
                    : nextCoreFallback++;
                if (!cores.ContainsKey(num)) cores[num] = Math.Round(mhz, 1);
            }
        }

        IReadOnlyList<CpuCoreReading>? coreList = cores.Count > 0
            ? cores.OrderBy(kv => kv.Key).Select(kv => new CpuCoreReading(kv.Key, null, kv.Value, null)).ToList()
            : null;
        return new Reading(bestTemp, bestPower, coreList);
    }

    private static bool IsNonCpuSensor(string sensor, string label) =>
        sensor.Contains("GPU", StringComparison.OrdinalIgnoreCase)
        || label.Contains("GPU", StringComparison.OrdinalIgnoreCase)
        || sensor.Contains("NVMe", StringComparison.OrdinalIgnoreCase)
        || sensor.Contains("S.M.A.R.T", StringComparison.OrdinalIgnoreCase)
        || label.Contains("DIMM", StringComparison.OrdinalIgnoreCase)
        || label.Contains("DRAM", StringComparison.OrdinalIgnoreCase)
        || label.Contains("Memory", StringComparison.OrdinalIgnoreCase);

    private static bool IsCpuSensor(string sensor, string label) =>
        sensor.StartsWith("CPU", StringComparison.OrdinalIgnoreCase)
        || sensor.Contains("Core", StringComparison.OrdinalIgnoreCase)
        || label.Contains("CPU", StringComparison.OrdinalIgnoreCase)
        || label.Contains("Core", StringComparison.OrdinalIgnoreCase)
        || label.Contains("Tctl", StringComparison.OrdinalIgnoreCase)
        || label.Contains("Tdie", StringComparison.OrdinalIgnoreCase);

    private static int CpuTempRank(string sensor, string label)
    {
        var preferDts = sensor.StartsWith("CPU", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        if (label.Contains("CPU Package", StringComparison.OrdinalIgnoreCase)
            || label.Contains("Tctl", StringComparison.OrdinalIgnoreCase)
            || label.Contains("Tdie", StringComparison.OrdinalIgnoreCase)
            || label.Contains("CPU Die", StringComparison.OrdinalIgnoreCase))
            return 4 + preferDts;
        if (label.Contains("Core Max", StringComparison.OrdinalIgnoreCase)
            || label.Contains("CPU IA Cores", StringComparison.OrdinalIgnoreCase)
            || label.Contains("Core Average", StringComparison.OrdinalIgnoreCase))
            return 3 + preferDts;
        if (label.Equals("CPU", StringComparison.OrdinalIgnoreCase)
            || label.Contains("CPU Temp", StringComparison.OrdinalIgnoreCase))
            return 2 + preferDts;
        return 1;
    }

    private static int CpuPowerRank(string label)
    {
        if (label.Contains("CPU Package Power", StringComparison.OrdinalIgnoreCase)
            || label.Contains("CPU PPT", StringComparison.OrdinalIgnoreCase)
            || label.Equals("CPU Power", StringComparison.OrdinalIgnoreCase))
            return 3;
        if (label.Contains("Package Power", StringComparison.OrdinalIgnoreCase)
            || label.Contains("Package", StringComparison.OrdinalIgnoreCase))
            return 2;
        return 1;
    }

    private static bool TryReadCelsius(string value, string? raw, out double celsius)
    {
        celsius = 0;
        var isF = value.Contains("°F", StringComparison.OrdinalIgnoreCase) || value.EndsWith(" F", StringComparison.OrdinalIgnoreCase);
        var isC = value.Contains("°C", StringComparison.OrdinalIgnoreCase) || value.EndsWith(" C", StringComparison.OrdinalIgnoreCase);
        if (!isC && !isF) return false;
        if (!TryParseNumber(raw, value, out var n)) return false;
        celsius = isF ? (n - 32.0) * 5.0 / 9.0 : n;
        return true;
    }

    private static bool TryReadWatts(string value, string? raw, out double watts)
    {
        watts = 0;
        if (!value.EndsWith(" W", StringComparison.OrdinalIgnoreCase) && !value.EndsWith("W", StringComparison.OrdinalIgnoreCase))
            return false;
        if (value.Contains("mW", StringComparison.OrdinalIgnoreCase)) return false;
        return TryParseNumber(raw, value, out watts);
    }

    private static bool TryReadMhz(string value, string? raw, out double mhz)
    {
        mhz = 0;
        var isGhz = value.Contains("GHz", StringComparison.OrdinalIgnoreCase);
        var isMhz = value.Contains("MHz", StringComparison.OrdinalIgnoreCase);
        if (!isGhz && !isMhz) return false;
        if (!TryParseNumber(raw, value, out var n)) return false;
        mhz = isGhz ? n * 1000.0 : n;
        return true;
    }

    private static bool TryParseNumber(string? raw, string formatted, out double number)
    {
        if (!string.IsNullOrWhiteSpace(raw)
            && double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number)
            && double.IsFinite(number))
            return true;
        var m = NumberPattern().Match(formatted.Replace(",", ""));
        if (m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number))
            return true;
        number = 0;
        return false;
    }

    [GeneratedRegex(@"-?\d+(?:\.\d+)?", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"(?:core|p-core|e-core)\s*#?\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CoreNumber();
}
