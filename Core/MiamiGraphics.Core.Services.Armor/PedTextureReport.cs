using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Armor;

public sealed record PedTextureReport(string Name, int Width, int Height, TextureFormat Format, int Mips, int PayloadBytes);
