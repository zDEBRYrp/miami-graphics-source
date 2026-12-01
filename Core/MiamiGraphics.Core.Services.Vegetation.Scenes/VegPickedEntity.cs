using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed record VegPickedEntity(string Ymap, uint Archetype, CEntityDef Def, VegPick Pick);
