namespace MiamiGraphics.Core.Parser;

public class PatchAction
{
	public ActionType Type { get; set; }

	public string TargetPath { get; set; }

	public string SourcePath { get; set; }

	public long Size { get; set; }

	public string Sha256 { get; set; }

	public bool IsWholeReplaceNestedRpf { get; set; }

	public bool PreserveAsIs { get; set; }
}
