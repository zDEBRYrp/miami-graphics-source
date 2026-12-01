namespace MiamiGraphics.Core.Services.OptLayers;

public abstract record OptLayerOp(OptLayerDef Def)
{
	public sealed record PutContainer(OptLayerDef Def, string Path) : OptLayerOp(Def);

	public sealed record DropContainer(OptLayerDef Def) : OptLayerOp(Def);

	public sealed record PutEntry(OptLayerDef Def, byte[] Bytes) : OptLayerOp(Def);

	public sealed record DeleteEntry(OptLayerDef Def) : OptLayerOp(Def);
}
