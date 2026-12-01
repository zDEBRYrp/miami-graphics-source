using System;
using System.IO;

namespace MiamiGraphics.Core.Services.OwnDlc;

public sealed record OwnDlcPack(string Name, string Device, int Order)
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

	public string PackDir(string gtaRoot)
	{
		return Path.Combine(gtaRoot, "update", "x64", "dlcpacks", Name);
	}

	public string DlcRpfPath(string gtaRoot)
	{
		return Path.Combine(PackDir(gtaRoot), "dlc.rpf");
	}

	public string DataFile(string file)
	{
		return Device + ":/x64/" + file;
	}
}
