namespace MiamiGraphics.Core.Native;

public sealed class MgCoreLoadResult
{
	public MgCore? Core { get; set; }

	public bool Loaded => Core != null;

	public MgCoreUnavailable Reason { get; set; }

	public string Message { get; set; } = "";

	public string? ActualSha256 { get; set; }

	public override string ToString()
	{
		if (!Loaded)
		{
			return $"{Reason}: {Message}";
		}
		return "загружено: " + Core.Version;
	}
}
