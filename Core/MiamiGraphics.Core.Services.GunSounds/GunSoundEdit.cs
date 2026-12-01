using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record GunSoundEdit
{
	public double VolumeDb { get; init; }

	public double PitchSt { get; init; }

	public double LowDb { get; init; }

	public double MidDb { get; init; }

	public double HighDb { get; init; }

	public double LowCutHz { get; init; }

	public double HighCutHz { get; init; }

	public double Punch { get; init; }

	public double Drive { get; init; }

	public double TrimStartMs { get; init; }

	public double TrimEndMs { get; init; }

	public double FadeInMs { get; init; }

	public double FadeOutMs { get; init; }

	public double Comp { get; init; }

	public double Room { get; init; }

	public double RoomSize { get; init; }

	public bool IsNeutral
	{
		get
		{
			if (VolumeDb == 0.0 && PitchSt == 0.0 && LowDb == 0.0 && MidDb == 0.0 && HighDb == 0.0 && LowCutHz <= 0.0 && HighCutHz <= 0.0 && Punch == 0.0 && Drive == 0.0 && TrimStartMs <= 0.0 && TrimEndMs <= 0.0 && FadeInMs <= 0.0 && FadeOutMs <= 0.0 && Comp <= 0.0)
			{
				return Room <= 0.0;
			}
			return false;
		}
	}

	public string Fingerprint
	{
		get
		{
			if (IsNeutral)
			{
				return "";
			}
			string s = string.Join("|", from v in new double[13]
				{
					VolumeDb, PitchSt, LowDb, MidDb, HighDb, LowCutHz, HighCutHz, Punch, Drive, TrimStartMs,
					TrimEndMs, FadeInMs, FadeOutMs
				}.Concat((!(Comp > 0.0) && !(Room > 0.0)) ? Array.Empty<double>() : new double[3] { Comp, Room, RoomSize })
				select Math.Round(v, 2).ToString(CultureInfo.InvariantCulture));
			return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 8).ToLowerInvariant();
		}
	}

	public GunSoundEdit Clamped()
	{
		return this with
		{
			VolumeDb = Math.Clamp(VolumeDb, -24.0, 12.0),
			PitchSt = Math.Clamp(PitchSt, -12.0, 12.0),
			LowDb = Math.Clamp(LowDb, -12.0, 12.0),
			MidDb = Math.Clamp(MidDb, -12.0, 12.0),
			HighDb = Math.Clamp(HighDb, -12.0, 12.0),
			LowCutHz = ((LowCutHz < 20.0) ? 0.0 : Math.Min(LowCutHz, 1000.0)),
			HighCutHz = ((HighCutHz < 1000.0) ? 0.0 : Math.Min(HighCutHz, 20000.0)),
			Punch = Math.Clamp(Punch, 0.0, 100.0),
			Drive = Math.Clamp(Drive, 0.0, 100.0),
			TrimStartMs = Math.Clamp(TrimStartMs, 0.0, 10000.0),
			TrimEndMs = Math.Clamp(TrimEndMs, 0.0, 10000.0),
			FadeInMs = Math.Clamp(FadeInMs, 0.0, 2000.0),
			FadeOutMs = Math.Clamp(FadeOutMs, 0.0, 4000.0),
			Comp = Math.Clamp(double.IsFinite(Comp) ? Comp : 0.0, 0.0, 100.0),
			Room = Math.Clamp(double.IsFinite(Room) ? Room : 0.0, 0.0, 100.0),
			RoomSize = ((RoomSize <= 0.0 || !double.IsFinite(RoomSize)) ? 0.0 : Math.Clamp(RoomSize, 0.2, 4.0))
		};
	}
}
