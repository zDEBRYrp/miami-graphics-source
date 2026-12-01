using System;
using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.PcDiag;

public static class PcDiagDiskRating
{
	public static PartRating Rate(PcSnapshot snap)
	{
		IReadOnlyList<DiskInfo> readOnlyList = snap.Disks ?? Array.Empty<DiskInfo>();
		DiskMedia gameMedia = snap.Game?.Media ?? DiskMedia.Unknown;
		if (gameMedia == DiskMedia.Hdd)
		{
			return new PartRating(PartTier.D, Loc.T("pcdiag.disk.hdd"));
		}
		List<DiskInfo> sameMedia = readOnlyList.Where((DiskInfo d) => d.Media == gameMedia).ToList();
		DiskBus diskBus = ((sameMedia.Count == 1) ? sameMedia[0].Bus : ((sameMedia.Count > 1 && sameMedia.All((DiskInfo d) => d.Bus == sameMedia[0].Bus)) ? sameMedia[0].Bus : DiskBus.Unknown));
		if (gameMedia == DiskMedia.Ssd || gameMedia == DiskMedia.Scm)
		{
			return diskBus switch
			{
				DiskBus.Nvme => new PartRating(PartTier.S, Loc.T("pcdiag.disk.nvme")), 
				DiskBus.Sata => new PartRating(PartTier.A, Loc.T("pcdiag.disk.sata")), 
				DiskBus.Usb => new PartRating(PartTier.B, Loc.T("pcdiag.disk.usb")), 
				_ => new PartRating(PartTier.A, Loc.T("pcdiag.disk.ssd")), 
			};
		}
		if (readOnlyList.Count == 0)
		{
			return new PartRating(PartTier.Unknown, "");
		}
		bool flag = readOnlyList.Any((DiskInfo d) => d.Media == DiskMedia.Hdd);
		bool flag2 = readOnlyList.Any((DiskInfo d) => d.Bus == DiskBus.Nvme);
		return new PartRating(PartTier.Unknown, (flag2 && !flag) ? Loc.T("pcdiag.disk.unknownOnlySsd") : Loc.T("pcdiag.disk.unknown"));
	}
}
