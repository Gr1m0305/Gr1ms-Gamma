using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Gr1msGamma.App.Native;
using Gr1msGamma.Core.Effects;
using Microsoft.Extensions.Logging;

namespace Gr1msGamma.App.Engine;

/// <summary>
/// Vibrance (saturation) can't be done with a gamma ramp, so it goes to the AMD driver's own saturation control when
/// that covers every monitor (works in exclusive fullscreen, costs nothing), and otherwise to a Windows full-screen
/// color matrix (Magnification API: one setting for all monitors, borderless and windowed games only).
/// </summary>
/// <remarks>shortcut: NVIDIA cards use the Windows color matrix; NvAPI's digital vibrance would also cover exclusive fullscreen there.</remarks>
internal sealed class VibranceEngine(ILogger<VibranceEngine> logger, bool crashedLastTime) : IDisposable
{
    private readonly AmdSaturation? _amd = AmdSaturation.TryCreate(logger, crashedLastTime);
    private bool _magReady;
    private double _magPercent = 100;

    public string Method(IEnumerable<string> devices) =>
        _amd is not null && devices.All(_amd.Controls) ? "AMD driver saturation (works in every game mode)"
        : "Windows color filter (borderless and windowed games)";

    /// <param name="focusDevice">The game's monitor: its vibrance wins when only the one Windows matrix is available.</param>
    public void Apply(IReadOnlyDictionary<string, ColorSettings?> targets, string? focusDevice)
    {
        if (_amd is not null && targets.Keys.All(_amd.Controls))
        {
            foreach (var (device, color) in targets)
            {
                _amd.Set(device, color is null || color.Vibrance == 100 ? null : (int)Math.Round(color.Vibrance));
            }

            SetMatrix(100);
            return;
        }

        var focus = focusDevice is not null && targets.TryGetValue(focusDevice, out var f) ? f : null;
        SetMatrix((focus ?? targets.Values.FirstOrDefault(c => c is not null))?.Vibrance ?? 100);
    }

    public void RestoreAll()
    {
        _amd?.RestoreAll();
        SetMatrix(100);
    }

    public void Dispose()
    {
        RestoreAll();
        _amd?.Dispose();
        if (_magReady)
        {
            NativeMethods.MagUninitialize();
        }
    }

    private void SetMatrix(double percent)
    {
        if (percent == _magPercent)
        {
            return;
        }

        if (!_magReady)
        {
            _magReady = NativeMethods.MagInitialize();
            if (!_magReady)
            {
                logger.LogWarning("Vibrance: the Windows color filter isn't available");
                return;
            }
        }

        if (NativeMethods.MagSetFullscreenColorEffect(ToneMath.SaturationMatrix(percent)))
        {
            _magPercent = percent;
        }
        else
        {
            logger.LogWarning("Vibrance: Windows refused the color matrix ({Percent}%)", percent);
        }
    }
}

/// <summary>
/// The AMD driver's per-display saturation (ADL2 <c>Display_Color</c>, 0…200, 100 normal), loaded from atiadlxx.dll.
/// Each display's value at start is its normal, unless the last run crashed with effects on.
/// </summary>
internal sealed unsafe class AmdSaturation : IDisposable
{
    private const int Saturation = 4; // ADL_DISPLAY_COLOR_SATURATION
    private const int AdapterInfoSize = 1572;
    private const int DisplayInfoSize = 552;

    private readonly nint _library;
    private readonly nint _context;
    private readonly delegate* unmanaged[Cdecl]<nint, int, int, int, int, int> _set;
    private readonly delegate* unmanaged[Cdecl]<nint, int> _destroy;
    private readonly Dictionary<string, Display> _displays = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger _logger;

    private sealed class Display(int adapter, int index, int normal)
    {
        public int Adapter { get; set; } = adapter;
        public int Index { get; } = index;
        public int Normal { get; } = normal;
        public int Current { get; set; } = normal;
    }

    private AmdSaturation(nint library, nint context, ILogger logger)
    {
        _library = library;
        _context = context;
        _logger = logger;
        _set = (delegate* unmanaged[Cdecl]<nint, int, int, int, int, int>)NativeLibrary.GetExport(library, "ADL2_Display_Color_Set");
        _destroy = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(library, "ADL2_Main_Control_Destroy");
    }

    public static AmdSaturation? TryCreate(ILogger logger, bool crashedLastTime)
    {
        if (!NativeLibrary.TryLoad("atiadlxx.dll", out var library))
        {
            return null;
        }

        try
        {
            var create = (delegate* unmanaged[Cdecl]<delegate* unmanaged[Cdecl]<int, nint>, int, nint*, int>)NativeLibrary.GetExport(library, "ADL2_Main_Control_Create");
            nint context;
            if (create(&Allocate, 1, &context) != 0)
            {
                NativeLibrary.Free(library);
                return null;
            }

            var amd = new AmdSaturation(library, context, logger);
            amd.FindDisplays(crashedLastTime);
            if (amd._displays.Count == 0)
            {
                amd.Dispose();
                return null;
            }

            logger.LogInformation("Vibrance: AMD saturation on {Displays}", string.Join(", ", amd._displays.Keys));
            return amd;
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            logger.LogInformation("Vibrance: AMD driver library without saturation control ({Error})", ex.Message);
            NativeLibrary.Free(library);
            return null;
        }
    }

    public bool Controls(string device) => _displays.ContainsKey(device);

    /// <param name="percent">null: the display's normal value.</param>
    public void Set(string device, int? percent)
    {
        if (!_displays.TryGetValue(device, out var d))
        {
            return;
        }

        var value = Math.Clamp(percent ?? d.Normal, 0, 200);
        if (value == d.Current)
        {
            return;
        }

        if (_set(_context, d.Adapter, d.Index, Saturation, value) == 0)
        {
            d.Current = value;
        }
        else
        {
            _logger.LogWarning("Vibrance: the AMD driver refused saturation {Value} on {Device}", value, device);
        }
    }

    public void RestoreAll()
    {
        foreach (var device in _displays.Keys)
        {
            Set(device, null);
        }
    }

    public void Dispose()
    {
        _destroy(_context);
        NativeLibrary.Free(_library);
    }

    private void FindDisplays(bool crashedLastTime)
    {
        var count = (delegate* unmanaged[Cdecl]<nint, int*, int>)NativeLibrary.GetExport(_library, "ADL2_Adapter_NumberOfAdapters_Get");
        var adapterInfo = (delegate* unmanaged[Cdecl]<nint, byte*, int, int>)NativeLibrary.GetExport(_library, "ADL2_Adapter_AdapterInfo_Get");
        var displayInfo = (delegate* unmanaged[Cdecl]<nint, int, int*, nint*, int, int>)NativeLibrary.GetExport(_library, "ADL2_Display_DisplayInfo_Get");
        var get = (delegate* unmanaged[Cdecl]<nint, int, int, int, int*, int*, int*, int*, int*, int>)NativeLibrary.GetExport(_library, "ADL2_Display_Color_Get");

        int adapters;
        if (count(_context, &adapters) != 0 || adapters <= 0)
        {
            return;
        }

        var info = new byte[AdapterInfoSize * adapters];
        fixed (byte* p = info)
        {
            if (adapterInfo(_context, p, info.Length) != 0)
            {
                return;
            }
        }

        // Adapter index → the Windows display it drives (\\.\DISPLAY1).
        var deviceOf = new Dictionary<int, string>();
        var present = new List<int>();
        for (var i = 0; i < adapters; i++)
        {
            var offset = i * AdapterInfoSize;
            var index = BitConverter.ToInt32(info, offset + 4);
            deviceOf[index] = Encoding.ASCII.GetString(info, offset + 536, 256).TrimEnd('\0');
            if (BitConverter.ToInt32(info, offset + 792) != 0)
            {
                present.Add(index);
            }
        }

        foreach (var adapter in present)
        {
            int n;
            nint list;
            if (displayInfo(_context, adapter, &n, &list, 0) != 0 || list == 0)
            {
                continue;
            }

            try
            {
                for (var d = 0; d < n; d++)
                {
                    var entry = (byte*)list + d * DisplayInfoSize;
                    var index = *(int*)entry;
                    var logicalAdapter = *(int*)(entry + 8);
                    var flags = *(int*)(entry + 548);
                    if ((flags & 3) != 3 || !deviceOf.TryGetValue(logicalAdapter, out var device) || device.Length == 0 || _displays.ContainsKey(device))
                    {
                        continue; // not connected and mapped to the desktop
                    }

                    int current, normal, min, max, step;
                    var owner = logicalAdapter;
                    if (get(_context, owner, index, Saturation, &current, &normal, &min, &max, &step) != 0)
                    {
                        owner = adapter;
                        if (get(_context, owner, index, Saturation, &current, &normal, &min, &max, &step) != 0)
                        {
                            continue;
                        }
                    }

                    _displays[device] = new Display(owner, index, crashedLastTime ? normal : current);
                    _displays[device].Current = current;
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(list);
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint Allocate(int size) => Marshal.AllocCoTaskMem(size);
}
