using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Armor;

public sealed record ArmorSlot(string Server, char Gender, string Folder, int Drawable, int LetterCount, string SourceDlc, string Code, bool Verified, string? GameArchive, string? GameFolder, ArmorType Type = ArmorType.Light)
{
	public string Ped => PedSkeleton.PedName(Gender);

	public string YddBaseName => $"task_{Drawable:000}_u";

	public IReadOnlyList<string> Letters => Enumerable.Range(0, LetterCount).Select(PedTextureEncoder.LetterName).ToArray();

	public string DiffuseBaseName(int letterIndex)
	{
		if ((uint)letterIndex >= (uint)LetterCount)
		{
			throw new ArgumentOutOfRangeException("letterIndex", letterIndex, $"у слота {Code} букв {LetterCount}");
		}
		return PedTextureEncoder.DiffuseName("task", Drawable, letterIndex);
	}

	public string EntryPath(string fileName)
	{
		return Folder + "/" + fileName;
	}

	public byte[] ReadGameYdd(string gtaRoot)
	{
		return ReadGame(gtaRoot, GameFolder + "/" + YddBaseName + ".ydd");
	}

	public byte[] ReadGameLetter(string gtaRoot, int letterIndex)
	{
		return ReadGame(gtaRoot, GameFolder + "/" + DiffuseBaseName(letterIndex) + ".ytd");
	}

	public byte[] ReadGameYmt(string gtaRoot)
	{
		return ReadGame(gtaRoot, GameFolder + ".ymt");
	}

	public int ReadGameLetterCount(string gtaRoot)
	{
		byte[] data = ReadGameYmt(gtaRoot);
		RpfResourceFileEntry entry = RpfFile.CreateResourceFileEntry(ref data, 2u);
		PedFile pedFile = new PedFile();
		pedFile.Load(ResourceBuilder.Decompress(data), entry);
		MCPedVariationInfo mCPedVariationInfo = pedFile.VariationInfo ?? throw new InvalidDataException(Folder + ".ymt: нет CPedVariationInfo.");
		byte[] componentIndices = mCPedVariationInfo.ComponentIndices;
		int num = ((componentIndices != null && componentIndices.Length > 9) ? mCPedVariationInfo.ComponentIndices[9] : byte.MaxValue);
		MCPVComponentData[] componentData = mCPedVariationInfo.ComponentData3;
		if (num == 255 || componentData == null || num >= componentData.Length)
		{
			throw new InvalidDataException(Folder + ".ymt: в коллекции нет компонента task.");
		}
		MCPVDrawblData[] drawblData = componentData[num].DrawblData3;
		if (drawblData == null || Drawable >= drawblData.Length)
		{
			throw new InvalidDataException($"{Folder}.ymt: у task {drawblData?.Length ?? 0} drawable, слоту нужен {Drawable}.");
		}
		return drawblData[Drawable].TexData?.Length ?? 0;
	}

	private byte[] ReadGame(string gtaRoot, string inner)
	{
		if (GameArchive == null || GameFolder == null)
		{
			throw new InvalidOperationException("У слота " + Code + " нет ванильного донора в игре (слепой слот сервера).");
		}
		return PedSkeleton.ReadResource(Path.Combine(gtaRoot, GameArchive), GameArchive, inner);
	}
}
