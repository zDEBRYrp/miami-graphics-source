using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Armor;

public readonly record struct PedOverlay(Texture Texture, float Opacity, byte[]? Tint = null);
