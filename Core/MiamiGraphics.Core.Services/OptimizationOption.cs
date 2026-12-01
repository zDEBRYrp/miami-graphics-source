using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed record OptimizationOption(int Idx, IReadOnlyDictionary<string, string> Name, IReadOnlyDictionary<string, string> ProgressMessage, string PreviewUrl, string FpsLabel, IReadOnlyDictionary<string, string> Settings, IReadOnlyList<OptimizationFileEdit> FileEdits);
