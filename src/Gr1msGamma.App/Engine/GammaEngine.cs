using System.IO;
using Gr1msGamma.App.Native;
using Gr1msGamma.App.Services;
using Gr1msGamma.Core.Effects;
using Microsoft.Extensions.Logging;

namespace Gr1msGamma.App.Engine;

/// <summary>
/// Sets each monitor's gamma ramp (the table the graphics card uses on its way to the screen, so it works in every
/// game, fullscreen included, and costs no performance).
/// </summary>
/// <remarks>
/// <para>The ramp found on each monitor the first time it is seen is kept as its "normal" (it may hold a calibration),
/// and every preset is applied through it. A ramp far from linear is taken to be left over from a crash (ours or another
/// tool's) and plain linear is used instead; so is everything after a crash that left our marker file.</para>
/// <para>Windows refuses ramps it thinks are too extreme unless <c>GdiICMGammaRange</c> is set (see
/// <see cref="GammaRange"/>). A refused preset is applied as strongly as Windows allows, and <see cref="Limited"/>
/// says how strongly.</para>
/// </remarks>
internal sealed class GammaEngine(ILogger<GammaEngine> logger)
{
    // Further than ~19% from linear anywhere is not a calibration.
    private const int LeftoverThreshold = 0x3000;

    private static readonly double[] Strengths = [1.0, 0.8, 0.6, 0.4, 0.2];

    private readonly Dictionary<string, ushort[]> _baseline = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ushort[]> _applied = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _limited = new(StringComparer.OrdinalIgnoreCase);
    private readonly bool _crashedLastTime = File.Exists(AppPaths.EffectsMarker);

    /// <summary>Monitors where Windows allowed only part of the preset: device → strength (0 = none of it).</summary>
    public IReadOnlyDictionary<string, double> Limited => _limited;

    /// <summary>Monitors whose ramp could not be read or set at all (HDR on, a remote session, some virtual displays).</summary>
    public HashSet<string> Unsupported { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Puts each monitor's ramp in place: its preset, or its normal ramp when the preset is null or changes no tone.</summary>
    public void Apply(IReadOnlyDictionary<string, ColorSettings?> targets)
    {
        foreach (var (device, color) in targets)
        {
            if (Baseline(device) is not { } baseline)
            {
                continue;
            }

            if (color is not { NeedsRamp: true })
            {
                if (_applied.Remove(device))
                {
                    SetRamp(device, baseline);
                }

                _limited.Remove(device);
                continue;
            }

            var want = ToneMath.BuildRamp(color, baseline);
            if (_applied.TryGetValue(device, out var current) && current.AsSpan().SequenceEqual(want))
            {
                continue;
            }

            Set(device, baseline, want);
        }

        UpdateMarker();
    }

    /// <summary>
    /// Puts back ramps something else replaced: many games reset the ramp when they start or change resolution, and
    /// Windows does after sleep, a display change or a UAC prompt.
    /// </summary>
    public void Reassert()
    {
        foreach (var (device, ramp) in _applied)
        {
            var now = GetRamp(device);
            if (now is null || ToneMath.MaxDifference(now, ramp) > 512)
            {
                logger.LogDebug("Gamma: {Device} was reset; applying again", device);
                SetRamp(device, ramp);
            }
        }
    }

    /// <summary>Monitors were added, removed or changed mode: forget what we knew so it is read again.</summary>
    public void DisplaysChanged(IEnumerable<string> devices)
    {
        var present = devices.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var gone in _baseline.Keys.Where(d => !present.Contains(d)).ToList())
        {
            _baseline.Remove(gone);
            _applied.Remove(gone);
            _limited.Remove(gone);
        }

        // Windows may have reset the others: an empty "applied" ramp makes the next Apply set every one again.
        foreach (var device in _applied.Keys.ToList())
        {
            _applied[device] = [];
        }

        Unsupported.Clear();
    }

    /// <summary>Every monitor back to normal (on exit, and when effects are switched off).</summary>
    public void RestoreAll()
    {
        foreach (var device in _applied.Keys.ToList())
        {
            SetRamp(device, _baseline[device]);
        }

        _applied.Clear();
        _limited.Clear();
        UpdateMarker();
    }

    private void Set(string device, ushort[] baseline, ushort[] want)
    {
        foreach (var strength in Strengths)
        {
            var ramp = strength == 1 ? want : ToneMath.Blend(baseline, want, strength);
            if (SetRamp(device, ramp))
            {
                _applied[device] = ramp;
                if (strength < 1)
                {
                    _limited[device] = strength;
                    logger.LogInformation("Gamma: Windows limited {Device} to {Strength:P0} of the preset", device, strength);
                }
                else
                {
                    _limited.Remove(device);
                }

                return;
            }
        }

        _limited[device] = 0;
        if (_applied.Remove(device))
        {
            SetRamp(device, baseline);
        }

        logger.LogWarning("Gamma: Windows refused every ramp for {Device}", device);
    }

    private ushort[]? Baseline(string device)
    {
        if (_baseline.TryGetValue(device, out var known))
        {
            return known;
        }

        var ramp = GetRamp(device);
        if (ramp is null)
        {
            if (Unsupported.Add(device))
            {
                logger.LogInformation("Gamma: {Device} has no gamma ramp (HDR, remote or virtual display?)", device);
            }

            return null;
        }

        var identity = ToneMath.IdentityRamp();
        var distance = ToneMath.MaxDifference(ramp, identity);
        if (_crashedLastTime || distance > LeftoverThreshold)
        {
            logger.LogInformation("Gamma: {Device} starts from linear (crash marker: {Crash}, distance {Distance})", device, _crashedLastTime, distance);
            ramp = identity;
        }

        _baseline[device] = ramp;
        return ramp;
    }

    /// <summary>Marks that ramps are changed, so a crash is noticed next time (see the class remarks).</summary>
    private void UpdateMarker()
    {
        try
        {
            if (_applied.Count > 0)
            {
                Directory.CreateDirectory(AppPaths.Root);
                File.WriteAllText(AppPaths.EffectsMarker, "");
            }
            else
            {
                File.Delete(AppPaths.EffectsMarker);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static ushort[]? GetRamp(string device) =>
        WithDc(device, hdc =>
        {
            var ramp = new ushort[ToneMath.RampSize * 3];
            return NativeMethods.GetDeviceGammaRamp(hdc, ramp) ? ramp : null;
        });

    private static bool SetRamp(string device, ushort[] ramp) => WithDc(device, hdc => NativeMethods.SetDeviceGammaRamp(hdc, ramp));

    private static T? WithDc<T>(string device, Func<IntPtr, T> action)
    {
        var hdc = NativeMethods.CreateDC("DISPLAY", device, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero)
        {
            return default;
        }

        try
        {
            return action(hdc);
        }
        finally
        {
            NativeMethods.DeleteDC(hdc);
        }
    }
}

/// <summary>
/// Windows' <c>GdiICMGammaRange</c> value: 256 lets programs set any gamma ramp. Writing it needs admin rights once
/// (<c>--unlock-gamma-range</c> runs elevated just for that).
/// </summary>
internal static class GammaRange
{
    private const string KeyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ICM";
    private const string ValueName = "GdiICMGammaRange";

    public static bool IsUnlocked
    {
        get
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) is int value && value >= 256;
        }
    }

    /// <summary>Elevated only. Returns the process exit code.</summary>
    public static int Unlock()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(KeyPath, writable: true);
            key.SetValue(ValueName, 256, Microsoft.Win32.RegistryValueKind.DWord);
            return 0;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return 1;
        }
    }

    /// <summary>Starts this exe elevated to write the value (Windows asks the user). False if they said no.</summary>
    public static bool RequestUnlock()
    {
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--unlock-gamma-range")
            {
                UseShellExecute = true,
                Verb = "runas",
            });
            process?.WaitForExit(30_000);
            return process is { HasExited: true, ExitCode: 0 };
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false; // the UAC prompt was declined
        }
    }
}
