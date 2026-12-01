namespace MiamiGraphics.Core.Services;

public sealed class YtdRenameResult
{
	public bool Success { get; private set; }

	public byte[] OutputBytes { get; private set; }

	public string ErrorMessage { get; private set; }

	public bool WasNoOp { get; private set; }

	public static YtdRenameResult Ok(byte[] bytes)
	{
		return new YtdRenameResult
		{
			Success = true,
			OutputBytes = bytes
		};
	}

	public static YtdRenameResult Fail(string msg)
	{
		return new YtdRenameResult
		{
			Success = false,
			ErrorMessage = msg
		};
	}

	public static YtdRenameResult Skip(byte[] bytes, string msg)
	{
		return new YtdRenameResult
		{
			Success = true,
			OutputBytes = bytes,
			WasNoOp = true,
			ErrorMessage = msg
		};
	}
}
