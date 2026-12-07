namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxFlags
{
	public bool OwnHidden { get; set; }

	public bool Hits { get; set; }

	public bool DlcMount { get; set; }

	public bool Shotgun { get; set; }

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
