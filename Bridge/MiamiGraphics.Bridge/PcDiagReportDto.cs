using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record PcDiagReportDto(string CpuName, int CpuCores, int CpuThreads, int CpuL3Mb, string CpuTier, string CpuFamily, bool CpuHybrid, bool CpuX3D, bool CpuLaptop, int RamTotalGb, int RamSlotsTotal, string RamTier, string RamTierNote, List<PcDiagRamStickDto> RamSticks, int RamChannels, List<PcDiagDiskDto> Disks, List<PcDiagGpuDto> Gpus, string PowerScheme, string PowerKind, bool VbsRunning, bool GameDvrOn, bool HasBattery, string OsCaption, int DisplayWidth, int DisplayHeight, int DisplayCurrentHz, int DisplayMaxHz, List<PcDiagMonitorDto> Monitors, bool NetWired, bool NetWireless, bool NetVpn, string GtaPath, string GtaDiskMedia, string DiskTier, string DiskTierNote, List<PcDiagBgDto> Background, List<string> SensorErrors, List<PcDiagFindingDto> Findings, long ElapsedMs);
