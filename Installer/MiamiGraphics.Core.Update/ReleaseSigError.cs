namespace MiamiGraphics.Core.Update;

public enum ReleaseSigError
{
	None,
	Missing,
	Malformed,
	UnknownKey,
	RevokedKey,
	BadSignature,
	WrongChannel,
	WrongVersion,
	NotNewer
}
