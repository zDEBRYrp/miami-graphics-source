using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record OptimizationApplyResultDto(bool Success, string? ErrorMessage, IReadOnlyList<OptimizationKeyChangeDto> Changes, IReadOnlyList<string> Warnings, string TargetPath, string? BackupPath, bool GameWasRunning, bool BaselineCaptured, int ModArchivesTouched = 0, IReadOnlyList<string>? ModChanged = null, IReadOnlyList<OptimizationModNoteDto>? ModNotes = null);
