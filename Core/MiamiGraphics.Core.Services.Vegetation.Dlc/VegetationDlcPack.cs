using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Vegetation.Dlc;

public sealed record VegetationDlcPack(string Name, string Device, int Order, int FirstStream, int LastStream)
{
	public string NameHash
	{
		get
		{
			if (!Device.StartsWith("dlc_", StringComparison.OrdinalIgnoreCase))
			{
				return Device;
			}
			string device = Device;
			return device.Substring(4, device.Length - 4);
		}
	}

	public string ChangeSet => "CCS_" + NameHash + "_STREAMING";

	public string DlcListItem => "dlcpacks:/" + Name + "/";

	public IEnumerable<int> Streams => Enumerable.Range(FirstStream, LastStream - FirstStream + 1);

	public string StreamDataFile(int stream)
	{
		return Device + ":/x64/" + VegetationDlcLayout.StreamFileName(stream);
	}
}
