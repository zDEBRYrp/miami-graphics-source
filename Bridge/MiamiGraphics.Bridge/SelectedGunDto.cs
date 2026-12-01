using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record SelectedGunDto(string GunpackId, string GunpackName, string GunId, string InternalName, string DisplayName, string BaseName, string WeaponPrefix, List<string> Files, string PackZipUrl, string PackZipSha256, DateTime SelectedAt);
