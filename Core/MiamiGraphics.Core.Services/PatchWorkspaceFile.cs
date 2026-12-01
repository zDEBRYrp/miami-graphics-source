using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class PatchWorkspaceFile
{
	public string TargetPath { get; init; } = "";

	public string PhysicalPath { get; init; } = "";

	public ActionType ActionType { get; set; }

	public string? ParentRpfPhysicalPath { get; set; }

	public string? InternalPathInRpf { get; set; }
}
