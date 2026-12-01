namespace MiamiGraphics.Core.Update;

public sealed record ReleaseSigResult(ReleaseSigError Error, SignedRelease? Release, string Detail)
{
	public bool Ok
	{
		get
		{
			if (Error == ReleaseSigError.None)
			{
				return Release != null;
			}
			return false;
		}
	}

	public string LocKey => Error switch
	{
		ReleaseSigError.Missing => "update.sig.missing", 
		ReleaseSigError.NotNewer => "update.sig.notNewer", 
		_ => "update.sig.invalid", 
	};
}
