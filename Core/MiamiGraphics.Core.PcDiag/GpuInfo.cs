using System;

namespace MiamiGraphics.Core.PcDiag;

public sealed record GpuInfo(string Name, long VramBytes, string DriverVersion, DateTime? DriverDate, bool IsIntegrated);
