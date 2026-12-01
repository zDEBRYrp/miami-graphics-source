namespace MiamiGraphics.Core.Parser;

public interface IPatchMutator
{
	string Name { get; }

	void Apply(string patchRootDirectory, DiffManifest manifest, string gtaRootPath);
}
