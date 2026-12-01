using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundPayload
{
	public List<GunSoundPayloadGroup> Groups { get; set; } = new List<GunSoundPayloadGroup>();

	public List<string> Warnings { get; set; } = new List<string>();

	public Dictionary<string, int> BankBytes { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	public List<string> Guns { get; set; } = new List<string>();

	public Dictionary<string, GunSoundBankReport> Banks { get; set; } = new Dictionary<string, GunSoundBankReport>(StringComparer.OrdinalIgnoreCase);

	public bool HasStartup => Group("startup") != null;

	public Dictionary<string, string> GunGroups => Banks.ToDictionary((KeyValuePair<string, GunSoundBankReport> k) => k.Key, (KeyValuePair<string, GunSoundBankReport> k) => k.Value.Group, StringComparer.OrdinalIgnoreCase);

	public GunSoundPayloadGroup? Group(string group)
	{
		return Groups.FirstOrDefault((GunSoundPayloadGroup g) => g.Group == group);
	}

	public List<GunSoundPayloadFile> Files()
	{
		List<GunSoundPayloadFile> list = new List<GunSoundPayloadFile>();
		foreach (GunSoundPayloadGroup group in Groups)
		{
			GunSoundGroupLayout layout = group.Layout;
			list.Add(new GunSoundPayloadFile(group.Group, layout.GameRelPath, group.Dat151));
			list.Add(new GunSoundPayloadFile(group.Group, layout.SoundsRelPath, group.Dat54));
			foreach (var (fileName, bytes) in group.Awcs.OrderBy((KeyValuePair<string, byte[]> k) => k.Key, StringComparer.Ordinal))
			{
				list.Add(new GunSoundPayloadFile(group.Group, layout.AwcPath(fileName), bytes));
			}
		}
		return list;
	}
}
