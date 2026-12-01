using System;
using System.Collections.Generic;
using System.IO;

namespace MiamiGraphics.Core.Services.ReduxShots;

public static class CrosshairPreviewPipeline
{
	public sealed record Inputs(string Gfx, string? Ytd);

	public sealed class Output
	{
		public required string Card { get; init; }

		public required Dictionary<string, string> Variants { get; init; }

		public bool Kill { get; set; }

		public required List<string> Notes { get; set; }
	}

	public static Inputs? ResolveInputs(string workDir, string scratch)
	{
		ComponentFiles componentFiles = ComponentFiles.Open(workDir, "crosshair", "hud_reticle.gfx", scratch);
		if (componentFiles == null)
		{
			return null;
		}
		return new Inputs(componentFiles.Main, componentFiles.Find("hud_reticle.ytd", "x64/data/cdimages/scaleform_generic.rpf/hud_reticle.ytd"));
	}

	public static Output Run(FfdecCli ff, string template, Inputs inp, string outDir, Action<string>? progress = null, double backgroundBlur = 0.0, uint videoQuality = 95u)
	{
		Directory.CreateDirectory(outDir);
		progress?.Invoke("слои прицела");
		CrosshairLayers crosshairLayers = CrosshairLayers.Build(ff, inp.Gfx, inp.Ytd, Path.Combine(template, "xh_tex"), Path.Combine(outDir, "_work"));
		List<string> list = new List<string>(crosshairLayers.Notes);
		if (crosshairLayers.MissingTextures.Count > 0)
		{
			list.Add("нет текстур: " + string.Join(", ", crosshairLayers.MissingTextures));
		}
		CrosshairLayers.Kill killFx = crosshairLayers.KillFx;
		if ((object)killFx != null)
		{
			list.Add($"эффект убийства: {killFx.Section}, кадров {killFx.Frames.Count}{(killFx.Custom ? ", скрипт пака" : "")}");
		}
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arialbd.ttf");
		if (!File.Exists(text))
		{
			throw new FileNotFoundException("нет шрифта Arial Bold", text);
		}
		string background = Path.Combine(template, "arena_vex.png");
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		string card = Path.Combine(outDir, "card_complex.webp");
		string[] array = new string[2] { "complex", "simple" };
		foreach (string text2 in array)
		{
			progress?.Invoke("видео прицела: " + ((text2 == "complex") ? "сложный" : "простой"));
			CrosshairCard c = new CrosshairCard(crosshairLayers, text2, background, text, backgroundBlur);
			c.Frame(0.0).SaveWebp(Path.Combine(outDir, "card_" + text2 + ".webp"), 95);
			string text3 = Path.Combine(outDir, "anim_" + text2 + ".mp4");
			Mp4Writer.Encode(text3, 1920, 1080, 30, c.FrameCount(), (int num) => c.Frame((double)num / 30.0).Px, videoQuality);
			dictionary[(text2 == "complex") ? "base" : "simple"] = text3;
		}
		Output output = new Output
		{
			Card = card,
			Notes = list,
			Variants = dictionary
		};
		CrosshairLayers.Kill killFx2 = crosshairLayers.KillFx;
		int kill;
		if ((object)killFx2 != null)
		{
			List<CrosshairLayers.KillFrame> frames = killFx2.Frames;
			if (frames != null)
			{
				kill = ((frames.Count > 0) ? 1 : 0);
				goto IL_0294;
			}
		}
		kill = 0;
		goto IL_0294;
		IL_0294:
		output.Kill = (byte)kill != 0;
		output.Notes = list;
		return output;
	}
}
