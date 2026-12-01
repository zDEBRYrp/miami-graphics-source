namespace MiamiGraphics.Shell.Admin;

public static class GunpackInboxStatuses
{
	public const string New = "new";

	public const string Processing = "processing";

	public const string Processed = "processed";

	public const string Rejected = "rejected";

	public const string Error = "error";

	public static readonly string[] Open = new string[3] { "new", "processing", "error" };

	public static bool CanTake(string? status)
	{
		if (status == "new" || status == "error")
		{
			return true;
		}
		return false;
	}
}
