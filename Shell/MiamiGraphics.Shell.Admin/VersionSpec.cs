using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class VersionSpec
{
	public int Slot { get; set; }

	public string Label { get; set; } = string.Empty;

	public string SourceUpdateRpfPath { get; set; } = string.Empty;

	public string TempWorkDir { get; set; } = string.Empty;

	public long SizeBytes { get; set; }

	public string TargetGtaVersion { get; set; } = string.Empty;

	public Dictionary<string, ReduxComponentInfo> Components { get; set; } = new Dictionary<string, ReduxComponentInfo>();

	public string SourceSha256 { get; set; } = string.Empty;
}
