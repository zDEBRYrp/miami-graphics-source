using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services;

internal static class VertexDeclarationExt
{
	public static bool HasSemantic(this VertexDeclaration decl, VertexSemantics sem)
	{
		try
		{
			if (decl.GetComponentType((int)sem) == VertexComponentType.Nothing)
			{
				return false;
			}
			return decl.GetComponentOffset((int)sem) >= 0;
		}
		catch
		{
			return false;
		}
	}
}
