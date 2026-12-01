namespace MiamiGraphics.Shell.Services;

public sealed class DeltaUpdateResult
{
	public bool Applying { get; init; }

	public bool NoOp { get; init; }

	public string? Error { get; init; }

	public long DownloadedBytes { get; init; }

	public int FilesChanged { get; init; }

	public static DeltaUpdateResult Fail(string error)
	{
		return new DeltaUpdateResult
		{
			Error = error
		};
	}
}
