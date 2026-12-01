using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.PcDiag;

public sealed record PcSnapshot(DateTime TakenAtUtc, CpuInfo? Cpu, IReadOnlyList<RamStickInfo> RamSticks, int RamSlotsTotal, long TotalRamBytes, IReadOnlyList<DiskInfo> Disks, IReadOnlyList<GpuInfo> Gpus, PowerInfo? Power, SecurityInfo? Security, GameDvrInfo? GameDvr, OsInfo? Os, bool HasBattery, IReadOnlyList<ServiceStateInfo> Services, IReadOnlyList<AutostartEntry> Autostart, IReadOnlyList<HeavyProcessInfo> HeavyProcesses, DisplayModeInfo? Display, IReadOnlyList<MonitorInfo> Monitors, NetworkInfo? Network, PagefileInfo? Pagefile, WinFeaturesInfo? WinFeatures, BcdInfo? Bcd, GameInstallInfo? Game, IReadOnlyList<AvProductInfo> AvProducts, PrefetchInfo? Prefetch, GameProcessInfo? GameProcess, PowerDetailsInfo? PowerDetails, VisualFxInfo? VisualFx, IReadOnlyDictionary<string, string> CollectorErrors);
