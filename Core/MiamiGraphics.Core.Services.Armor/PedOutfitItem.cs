namespace MiamiGraphics.Core.Services.Armor;

public sealed record PedOutfitItem(string Kind, string Folder, string Ydd, string Ytd, string Title, int Id = -1, string? Letter = null, bool FitUnderVests = true);
