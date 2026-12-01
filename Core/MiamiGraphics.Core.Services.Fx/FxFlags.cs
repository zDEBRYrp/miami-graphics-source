namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxFlags
{
	public bool OwnHidden { get; init; }

	public bool Hits { get; init; }

	public bool DlcMount { get; init; }

	public bool Shotgun { get; init; }

	public static FxFlags Current => new FxFlags
	{
		OwnHidden = false,
		Hits = true,
		DlcMount = false,
		Shotgun = false
	};

	public static FxFlags For(bool lab)
	{
		if (!lab)
		{
			return Current;
		}
		return new FxFlags
		{
			OwnHidden = true,
			Hits = true,
			DlcMount = true,
			Shotgun = true
		};
	}
}
