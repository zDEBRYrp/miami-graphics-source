using MiamiGraphics.Core.Injector;

namespace MiamiGraphics.Core.Services;

public sealed class RpfPatchInjector : IRpfPatchInjector
{
	private readonly RpfInjectEngine _engine;

	public string? LastError => _engine.LastError;

	public RpfPatchInjector(string gtaRootPath)
	{
		_engine = new RpfInjectEngine(gtaRootPath);
	}

	public bool InjectPatch(string patchDirectory)
	{
		return _engine.InjectPatch(patchDirectory);
	}
}
