using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.PcDiag;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed record OptLayerHardware(string GpuName, int VramMb, long RamBytes, int Threads, bool IntegratedOnly, bool Laptop)
{
	public static OptLayerHardware? From(PcSnapshot s)
	{
		List<GpuInfo> list = s.Gpus.Where((GpuInfo g) => !g.IsIntegrated).ToList();
		GpuInfo gpuInfo = list.OrderByDescending((GpuInfo g) => g.VramBytes).FirstOrDefault() ?? s.Gpus.OrderByDescending((GpuInfo g) => g.VramBytes).FirstOrDefault();
		if ((object)gpuInfo == null)
		{
			return null;
		}
		return new OptLayerHardware(gpuInfo.Name, (int)(gpuInfo.VramBytes / 1048576), s.TotalRamBytes, s.Cpu?.Threads ?? 0, list.Count == 0, s.HasBattery);
	}
}
