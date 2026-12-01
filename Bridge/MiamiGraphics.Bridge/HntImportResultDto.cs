namespace MiamiGraphics.Bridge;

public sealed record HntImportResultDto(bool Success, string? ErrorMessage, HntInstallStepResultDto? ReduxStep, HntInstallStepResultDto? GunpackStep, HntInstallStepResultDto? SelectedGunsStep, HntInstallStepResultDto? ComponentsStep = null, HntInstallStepResultDto? ItemsStep = null);
