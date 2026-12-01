using System.Collections.Generic;
using MiamiGraphics.Core.Gunsmith;

namespace MiamiGraphics.Shell.Services;

public static class HunterGunsSelectedRpfBuilder
{
	public sealed record BuildResult(bool Success, string Message, long FinalSize, string Sha256, int GunFilesAdded, int OverlayMagsAdded, int SkippedBroken = 0);

	public const string OutputRpfName = "hunter_guns_selected.rpf";

	public static BuildResult Build(IReadOnlyDictionary<string, byte[]> gunFilesByName, string overlayMagsDir, string templatePath)
	{
		return BuildToBytes(gunFilesByName, overlayMagsDir, templatePath).result;
	}

	public static (BuildResult result, byte[] bytes) BuildToBytes(IReadOnlyDictionary<string, byte[]> gunFilesByName, string overlayMagsDir, string templatePath, bool addStubs = true)
	{
		var (buildResult, item) = SelectedGunsRpfBuilder.BuildToBytes(gunFilesByName, overlayMagsDir, templatePath, addStubs);
		return (result: new BuildResult(buildResult.Success, buildResult.Message, buildResult.FinalSize, buildResult.Sha256, buildResult.GunFilesAdded, buildResult.OverlayMagsAdded, buildResult.SkippedBroken), bytes: item);
	}
}
