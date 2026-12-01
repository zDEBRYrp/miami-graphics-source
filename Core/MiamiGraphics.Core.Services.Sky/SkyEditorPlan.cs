using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Sky;

public sealed record SkyEditorPlan(Dictionary<string, byte[]> Writes, SkyEditorState State, Dictionary<string, byte[]> Backups, List<string> Notes);
