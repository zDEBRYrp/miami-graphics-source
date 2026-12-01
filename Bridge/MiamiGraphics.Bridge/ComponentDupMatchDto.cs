namespace MiamiGraphics.Bridge;

public sealed record ComponentDupMatchDto(string Kind, string ReduxId, string ReduxName, string VersionId, int Slot, string Label);
