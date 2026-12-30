using Xunit;

namespace PhoneBox.Agent.Tests;

public sealed class HwInfoSensorsTests
{
    [Fact]
    public void ParsesCpuTempPowerAndClocksAndIgnoresGpuEntries()
    {
        var reading = HwInfoSensors.Parse([
            new("CPU [#0]: Intel Core i9-14900KF", "P-core 0 Clock", "5,700.0 MHz", "5700.0"),
            new("CPU [#0]: Intel Core i9-14900KF", "P-core 1 Clock", "5,650.5 MHz", "5650.5"),
            new("CPU [#0]: Intel Core i9-14900KF: DTS", "CPU Package", "73 °C", "73"),
            new("CPU [#0]: Intel Core i9-14900KF: Enhanced", "CPU Package Power", "84.6 W", "84.62"),
            new("ASUS ROG STRIX Z790-A", "CPU", "1,293 RPM", "1293"),
            new("dGPU [#0]: NVIDIA GeForce RTX 5080", "GPU Temperature", "43.4 °C", "43.4"),
            new("dGPU [#0]: NVIDIA GeForce RTX 5080", "GPU Power", "50.5 W", "50.5"),
        ]);

        Assert.Equal(73.0, reading.Temp);
        Assert.Equal(84.6, reading.Power);
        Assert.NotNull(reading.Cores);
        Assert.Equal(2, reading.Cores!.Count);
        Assert.Equal(5700.0, reading.Cores[0].ClockMhz);
        Assert.Equal(5650.5, reading.Cores[1].ClockMhz);
    }

    [Fact]
    public void ConvertsFahrenheitAndPrefersCpuPackageOverMotherboardCpu()
    {
        var reading = HwInfoSensors.Parse([
            new("Motherboard", "CPU", "140 °F", "140"),
            new("CPU [#0]: AMD Ryzen 9", "CPU (Tctl/Tdie)", "68.5 °C", "68.5"),
        ]);

        Assert.Equal(68.5, reading.Temp);
        Assert.Null(reading.Power);
    }
}
