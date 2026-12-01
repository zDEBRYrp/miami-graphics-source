using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class TracerMixService
{
	public static bool Apply(TracerMixRequest request)
	{
		if (request == null)
		{
			throw new ArgumentNullException("request");
		}
		int num = 0;
		for (int i = 0; i < request.Donors.Count; i++)
		{
			TracerMixDonor donor = request.Donors[i];
			string suffix = $"_mgm{i + 1}";
			string text = TracerBuilderService.ResolveDonorCoreYpt(donor.DonorRoot) ?? TracerBuilderService.TryExtractDonorCoreFromNested(donor.DonorRoot);
			if (text == null || !File.Exists(text))
			{
				throw new FileNotFoundException(Loc.T("error.donorCoreYptNotFound", ("root", donor.DonorRoot)));
			}
			byte[] donorBytes = File.ReadAllBytes(text);
			Console.WriteLine($"[TracerMix] донор {donor.Key}: {text} ({donorBytes.Length} b), эффекты: {string.Join(", ", donor.Effects.OrderBy((string n) => n))}");
			TracerMixDonorResult result = new TracerMixDonorResult();
			request.Results[donor.Key] = result;
			Dictionary<string, byte[]> cache = new Dictionary<string, byte[]>(StringComparer.Ordinal);
			int num2 = TracerBuilderService.GraftBaseCores(request.Manifest, request.PatchRootDirectory, request.GtaRootPath, useCleanBaseline: false, null, GraftOnce, null, null, "TracerMix");
			if (num2 == 0)
			{
				return false;
			}
			num += num2;
			byte[] GraftOnce(byte[] core, string where)
			{
				string key = Convert.ToHexString(SHA256.HashData(core));
				if (cache.TryGetValue(key, out byte[] value))
				{
					return value;
				}
				byte[] array = TracerGraftService.Graft(core, donorBytes, donor.Effects.Contains, out TracerGraftService.Report report, isolate: true, suffix, i == 0);
				cache[key] = array;
				result.Textures.UnionWith(report.Textures);
				string value2;
				string key2;
				foreach (KeyValuePair<string, string> alias in report.Aliases)
				{
					alias.Deconstruct(out value2, out key2);
					string key3 = value2;
					string value3 = key2;
					result.Aliases[key3] = value3;
				}
				foreach (KeyValuePair<string, string> effectAlias in report.EffectAliases)
				{
					effectAlias.Deconstruct(out key2, out value2);
					string key4 = key2;
					string value4 = value2;
					result.EffectAliases.TryAdd(key4, value4);
				}
				result.Warnings.AddRange(report.Warnings.Select((string w) => where + ": " + w));
				Console.WriteLine($"[TracerMix] {donor.Key} {where}: {report}" + ((report.StrippedAliases > 0) ? $"; снято прошлых псевдонимов {report.StrippedAliases}" : ""));
				return array;
			}
		}
		if (num <= 0)
		{
			return request.Donors.Count == 0;
		}
		return true;
	}
}
