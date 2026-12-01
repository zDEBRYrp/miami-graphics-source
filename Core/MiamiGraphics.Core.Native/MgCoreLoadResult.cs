namespace MiamiGraphics.Core.Native;

public sealed class MgCoreLoadResult
{
	public MgCore? Core { get; init; }

	public bool Loaded => Core != null;

	public MgCoreUnavailable Reason { get; init; }

	public string Message { get; init; } = "";

	public string? ActualSha256 { get; init; }

	public override string ToString()
	{
		if (!Loaded)
		{
			return $"{Reason}: {Message}";
		}
		return "загружено: " + Core.Version;
	}
}
