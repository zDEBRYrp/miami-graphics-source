namespace MiamiGraphics.Core.Services;

public interface IRpfPatchInjector
{
	string? LastError { get; }

	bool InjectPatch(string patchDirectory);
}
