using System.Collections.Generic;
using System.Linq;
using System.Text;
using MiamiGraphics.Core.Injector;

namespace MiamiGraphics.Core.Services.KillFx;

public static class KillFxStockTable
{
	public static byte[] WithKill(byte[] stockTable, IReadOnlyDictionary<string, string>? killBlocks)
	{
		if (killBlocks == null || killBlocks.Count == 0)
		{
			return stockTable;
		}
		bool flag = HasBom(stockTable);
		string text = KillFxApplier.Apply(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(flag ? stockTable[3..] : stockTable), killBlocks, out int _, out string _);
		if (text == null)
		{
			return stockTable;
		}
		byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text);
		if (!flag)
		{
			return bytes;
		}
		return new byte[3] { 239, 187, 191 }.Concat(bytes).ToArray();
	}

	public static Dictionary<string, string> KillBlocksFrom(IEnumerable<byte[]> liveTables)
	{
		return KillFxModifiers.OnlyKill(TimecycleModsMerger.CollectModifierBlocks(liveTables.Select((byte[] b) => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(HasBom(b) ? b[3..] : b))));
	}

	private static bool HasBom(byte[] b)
	{
		if (b.Length >= 3 && b[0] == 239 && b[1] == 187)
		{
			return b[2] == 191;
		}
		return false;
	}
}
