using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.Native;

public static class MgCoreOps
{
	public readonly record struct Place(string? File, string? Out, string? Rpf, string? Entry, string? Journal, string? Keys)
	{
		public static Place OfFile(string file, string? output = null)
		{
			return new Place(file, output, null, null, null, null);
		}

		public static Place InArchive(string rpf, string entry, string? journal = null, string? keys = null)
		{
			return new Place(null, null, rpf, entry, journal, keys);
		}
	}

	private static Dictionary<string, object?> Args(Place at, string fileKey, params (string, object?)[] more)
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		if (at.Rpf != null)
		{
			dictionary["rpf"] = at.Rpf;
			dictionary["entry"] = at.Entry;
			dictionary["journal"] = at.Journal;
			dictionary["keys"] = at.Keys;
		}
		else
		{
			dictionary[fileKey] = at.File;
			dictionary["out"] = at.Out;
		}
		for (int i = 0; i < more.Length; i++)
		{
			(string, object?) tuple = more[i];
			string item = tuple.Item1;
			object item2 = tuple.Item2;
			dictionary[item] = item2;
		}
		return dictionary;
	}

	private static Task<MgCoreResult> Go(MgCore core, string op, Dictionary<string, object?> a, IReadOnlyDictionary<string, object?>? extra, IProgress<MgCoreProgress>? progress, CancellationToken ct)
	{
		if (extra != null)
		{
			foreach (var (key, value) in extra)
			{
				a[key] = value;
			}
		}
		return core.RunAsync(op, a, progress, ct);
	}

	public static Task<MgCoreResult> RpfApply(this MgCore core, string rpf, string journal, object? plan = null, string? planFile = null, string? keys = null, string? mode = null, string? name = null, bool? verifyAfter = null, uint? epoch = null, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return Go(core, "rpf.apply", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["journal"] = journal,
			["plan"] = plan,
			["plan_file"] = planFile,
			["keys"] = keys,
			["mode"] = mode,
			["name"] = name,
			["verify_after"] = verifyAfter,
			["epoch"] = epoch
		}, null, progress, ct);
	}

	public static Task<MgCoreResult> RpfUndo(this MgCore core, string rpf, string journal, uint? epoch = null)
	{
		return core.RunAsync("rpf.undo", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["journal"] = journal,
			["epoch"] = epoch
		});
	}

	public static Task<MgCoreResult> RpfRecover(this MgCore core, string rpf, string journal, uint? epoch = null)
	{
		return core.RunAsync("rpf.recover", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["journal"] = journal,
			["epoch"] = epoch
		});
	}

	public static Task<MgCoreResult> RpfHoles(this MgCore core, string rpf, string? path = null, string? keys = null, int? limit = null)
	{
		return core.RunAsync("rpf.holes", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["path"] = path,
			["keys"] = keys,
			["limit"] = limit
		});
	}

	public static Task<MgCoreResult> RpfPlanFromDelta(this MgCore core, string patch, string? rpf = null, string? outFile = null)
	{
		return core.RunAsync("rpf.plan_from_delta", new Dictionary<string, object>
		{
			["patch"] = patch,
			["rpf"] = rpf,
			["out"] = outFile
		});
	}

	public static Task<MgCoreResult> RpfCompact(this MgCore core, string rpf, string? keys = null, string? name = null, bool? verify = null, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("rpf.compact", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["keys"] = keys,
			["name"] = name,
			["verify"] = verify
		}, progress, ct);
	}

	public static Task<MgCoreResult> RpfRestoreClean(this MgCore core, string clean, string rpf, string? journal = null, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("rpf.restore_clean", new Dictionary<string, object>
		{
			["clean"] = clean,
			["rpf"] = rpf,
			["journal"] = journal
		}, progress, ct);
	}

	public static Task<MgCoreResult> RpfLs(this MgCore core, string rpf, string? keys = null, bool nested = false, int? limit = null)
	{
		return core.RunAsync("rpf.ls", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["keys"] = keys,
			["nested"] = nested,
			["limit"] = limit
		});
	}

	public static Task<MgCoreResult> RpfTree(this MgCore core, string rpf, string outFile, string? clean = null, string? keys = null, string? name = null)
	{
		return core.RunAsync("rpf.tree", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["out"] = outFile,
			["clean"] = clean,
			["keys"] = keys,
			["name"] = name
		});
	}

	public static Task<MgCoreResult> RpfRead(this MgCore core, string rpf, string entry, string outFile, string? keys = null, bool packed = false, bool overwrite = false)
	{
		return core.RunAsync("rpf.read", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["entry"] = entry,
			["out"] = outFile,
			["keys"] = keys,
			["packed"] = packed,
			["overwrite"] = overwrite
		});
	}

	public static Task<MgCoreResult> IndexOpen(this MgCore core, string game, string cache, string? keys = null, string? clean = null, bool textures = true, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("index.open", new Dictionary<string, object>
		{
			["game"] = game,
			["cache"] = cache,
			["keys"] = keys,
			["clean"] = clean,
			["textures"] = textures
		}, progress, ct);
	}

	public static Task<MgCoreResult> IndexClose(this MgCore core, string handle)
	{
		return core.RunAsync("index.close", new Dictionary<string, object> { ["handle"] = handle });
	}

	public static Task<MgCoreResult> IndexFind(this MgCore core, string handle, string? path = null, string? name = null, string? ext = null, int? limit = null, uint? from = null)
	{
		return core.RunAsync("index.find", new Dictionary<string, object>
		{
			["handle"] = handle,
			["path"] = path,
			["name"] = name,
			["ext"] = ext,
			["limit"] = limit,
			["from"] = from
		});
	}

	public static Task<MgCoreResult> IndexWinners(this MgCore core, string handle, string name, string? profile = null)
	{
		return core.RunAsync("index.winners", new Dictionary<string, object>
		{
			["handle"] = handle,
			["name"] = name,
			["profile"] = profile
		});
	}

	public static Task<MgCoreResult> IndexStats(this MgCore core, string handle)
	{
		return core.RunAsync("index.stats", new Dictionary<string, object> { ["handle"] = handle });
	}

	public static Task<MgCoreResult> YtdList(this MgCore core, Place at)
	{
		return core.RunAsync("ytd.list", Args(at, "ytd"));
	}

	public static Task<MgCoreResult> YtdList(this MgCore core, string handle, string path)
	{
		return core.RunAsync("ytd.list", new Dictionary<string, object>
		{
			["handle"] = handle,
			["path"] = path
		});
	}

	public static Task<MgCoreResult> YtdReplace(this MgCore core, Place at, string texture, string rgba, int width, int height, string? format = null, string? quality = null, int? levels = null, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("ytd.replace", Args(at, "ytd", ("texture", texture), ("rgba", rgba), ("width", width), ("height", height), ("format", format), ("quality", quality), ("levels", levels)), progress, ct);
	}

	public static Task<MgCoreResult> GfxInfo(this MgCore core, Place at)
	{
		return core.RunAsync("gfx.info", Args(at, "gfx"));
	}

	public static Task<MgCoreResult> MinimapTweaks(this MgCore core, Place at, object settings, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("minimap.tweaks", Args(at, "gfx", ("settings", settings)), progress, ct);
	}

	public static Task<MgCoreResult> MinimapPart(this MgCore core, string part, Place at, IReadOnlyDictionary<string, object?>? args = null, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return Go(core, "minimap.parts." + part, Args(at, part switch
		{
			"range" => "ymt", 
			"pause_zoom" => "meta", 
			"layout" => "frontend", 
			_ => "gfx", 
		}), args, progress, ct);
	}

	private static Dictionary<string, object?> Track(string rpf, string? journal, string keys, string baseRpf, string? layers, object? heal)
	{
		return new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["undo"] = journal,
			["keys"] = keys,
			["base"] = baseRpf,
			["layers"] = layers,
			["heal"] = heal
		};
	}

	public static Task<MgCoreResult> InstallRedux(this MgCore core, string rpf, string journal, string keys, string baseRpf, string patch, object? features = null, string? reduxId = null, bool reset = false, object? heal = null, string? layers = null, IReadOnlyDictionary<string, object?>? extra = null, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		Dictionary<string, object> dictionary = Track(rpf, journal, keys, baseRpf, layers, heal);
		dictionary["patch"] = patch;
		dictionary["features"] = features;
		dictionary["redux_id"] = reduxId;
		dictionary["reset"] = reset;
		return Go(core, "install.redux", dictionary, extra, progress, ct);
	}

	public static Task<MgCoreResult> InstallToggle(this MgCore core, string rpf, string journal, string keys, string baseRpf, object? enable = null, IEnumerable<string>? disable = null, object? heal = null, string? layers = null, IReadOnlyDictionary<string, object?>? extra = null, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		Dictionary<string, object> dictionary = Track(rpf, journal, keys, baseRpf, layers, heal);
		dictionary["enable"] = enable;
		dictionary["disable"] = disable?.ToArray();
		return Go(core, "install.toggle", dictionary, extra, progress, ct);
	}

	public static Task<MgCoreResult> ComposePreview(this MgCore core, string rpf, string keys, string baseRpf, object? enable = null, IEnumerable<string>? disable = null, string? mode = null, string? journal = null, string? layers = null, int? maxPaths = null, IReadOnlyDictionary<string, object?>? extra = null)
	{
		Dictionary<string, object> dictionary = Track(rpf, journal, keys, baseRpf, layers, null);
		dictionary["enable"] = enable;
		dictionary["disable"] = disable?.ToArray();
		dictionary["mode"] = mode;
		dictionary["max_paths"] = maxPaths;
		return Go(core, "compose.preview", dictionary, extra, null, default);
	}

	public static Task<MgCoreResult> InstallCompact(this MgCore core, string rpf, string keys, string? journal = null, string? layers = null, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken), string? name = null)
	{
		return core.RunAsync("install.compact", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["keys"] = keys,
			["undo"] = journal,
			["layers"] = layers,
			["name"] = name
		}, progress, ct);
	}

	public static Task<MgCoreResult> InstallLayers(this MgCore core, string rpf, string? journal = null, string? layers = null)
	{
		return core.RunAsync("install.layers", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["undo"] = journal,
			["layers"] = layers
		});
	}

	public static Task<MgCoreResult> InstallUndo(this MgCore core, string rpf, string journal, string? layers = null)
	{
		return core.RunAsync("install.undo", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["undo"] = journal,
			["layers"] = layers
		});
	}

	public static Dictionary<string, object?> CacheArg(string dir, long? budgetBytes = null, string? mode = null)
	{
		return new Dictionary<string, object>
		{
			["dir"] = dir,
			["budget_bytes"] = budgetBytes,
			["mode"] = mode
		};
	}

	public static Dictionary<string, object?> TrackExtra(string? compact = null, Dictionary<string, object?>? cache = null)
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		if (compact != null)
		{
			dictionary["compact"] = compact;
		}
		if (cache != null)
		{
			dictionary["cache"] = cache;
		}
		return dictionary;
	}

	public static Task<MgCoreResult> ComposeCachePut(this MgCore core, string rpf, string keys, string baseRpf, Dictionary<string, object?> cache, string? journal = null, string? layers = null, object? heal = null, CancellationToken ct = default(CancellationToken))
	{
		Dictionary<string, object> dictionary = Track(rpf, journal, keys, baseRpf, layers, heal);
		dictionary["cache"] = cache;
		return Go(core, "compose.cache_put", dictionary, null, null, ct);
	}

	public static Task<MgCoreResult> VersionInfo(this MgCore core)
	{
		return core.RunAsync("version");
	}

	public static Task<MgCoreResult> ReduxCleanVerify(this MgCore core, string setDir, string manifest, string patchSha256)
	{
		return core.RunAsync("redux.clean_verify", new Dictionary<string, object>
		{
			["set"] = setDir,
			["manifest"] = manifest,
			["patch_sha256"] = patchSha256
		});
	}

	public static Task<MgCoreResult> FxApply(this MgCore core, string game, string cache, string state, string journal, object want, string? keys = null, string? clean = null, string? update = null, bool? verify = null, IProgress<MgCoreProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("fx.apply", new Dictionary<string, object>
		{
			["game"] = game,
			["update"] = update,
			["cache"] = cache,
			["keys"] = keys,
			["clean"] = clean,
			["state"] = state,
			["journal"] = journal,
			["want"] = want,
			["verify"] = verify
		}, progress, ct);
	}

	public static Task<MgCoreResult> RpfSeal(this MgCore core, string rpf, string keys, string? name = null, string mode = "compat", CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("rpf.seal", new Dictionary<string, object>
		{
			["rpf"] = rpf,
			["keys"] = keys,
			["name"] = name,
			["mode"] = mode
		}, null, ct);
	}

	public static async Task<string[]> Ops(this MgCore core)
	{
		MgCoreResult mgCoreResult = await core.RunAsync("capi.ops");
		return mgCoreResult.Ok ? (from x in mgCoreResult.Result.GetProperty("ops").EnumerateArray()
			select x.GetString() ?? "").ToArray() : Array.Empty<string>();
	}

	public static Task<MgCoreResult> HudFontRead(this MgCore core, string gfx, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("hud.font_read", new Dictionary<string, object> { ["gfx"] = gfx }, null, ct);
	}

	public static Task<MgCoreResult> HudFontBuild(this MgCore core, string gfx, string font, IReadOnlyList<string> slots, string @out, bool allowHinted = false, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("hud.font_build", new Dictionary<string, object>
		{
			["gfx"] = gfx,
			["font"] = font,
			["slots"] = slots,
			["out"] = @out,
			["allow_hinted"] = allowHinted
		}, null, ct);
	}

	public static Task<MgCoreResult> HudFontNametags(this MgCore core, string gfx, string @out, bool remove = false, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("hud.font_nametags", new Dictionary<string, object>
		{
			["gfx"] = gfx,
			["out"] = @out,
			["remove"] = remove
		}, null, ct);
	}

	public static Task<MgCoreResult> HudReticleBuild(this MgCore core, string gfx, object spec, string @out, IReadOnlyList<object>? weapons = null, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("hud.reticle_build", new Dictionary<string, object>
		{
			["gfx"] = gfx,
			["spec"] = spec,
			["weapons"] = weapons,
			["out"] = @out
		}, null, ct);
	}

	public static Task<MgCoreResult> HudKillSignBridge(this MgCore core, string gfx, object? part, string @out, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("hud.kill_sign_bridge", new Dictionary<string, object>
		{
			["gfx"] = gfx,
			["part"] = part,
			["out"] = @out
		}, null, ct);
	}

	public static Task<MgCoreResult> HudHudBuild(this MgCore core, string gfx, object? ammo, object? sign, string? signDir, string @out, CancellationToken ct = default(CancellationToken), bool allowResize = false)
	{
		return core.RunAsync("hud.hud_build", new Dictionary<string, object>
		{
			["gfx"] = gfx,
			["ammo"] = ammo,
			["sign"] = sign,
			["sign_dir"] = signDir,
			["out"] = @out,
			["allow_resize"] = allowResize
		}, null, ct);
	}

	public static Task<MgCoreResult> LegitRedux(this MgCore core, string manifest, string patch, string? clean = null, string? game = null, string? keys = null, string? psoNames = null, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("legit.redux", new Dictionary<string, object>
		{
			["manifest"] = manifest,
			["patch"] = patch,
			["clean"] = clean,
			["game"] = game,
			["keys"] = keys,
			["pso_names"] = psoNames
		}, null, ct);
	}

	private static List<Dictionary<string, object?>>? Files(IEnumerable<(string Name, string File)>? files)
	{
		if (files == null)
		{
			return null;
		}
		return files.Select(((string Name, string File) f) =>
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object>();
			(dictionary["name"], dictionary["file"]) = f;
			return dictionary;
		}).ToList();
	}

	public static Task<MgCoreResult> WeaponsGunpackParse(this MgCore core, string dlc, string keys, string? name = null, string? outDir = null, bool previews = false, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("weapons.gunpack_parse", new Dictionary<string, object>
		{
			["dlc"] = dlc,
			["keys"] = keys,
			["name"] = name,
			["out"] = outDir,
			["previews"] = previews
		}, null, ct);
	}

	public static Task<MgCoreResult> WeaponsMutate(this MgCore core, string source, string outPath, string keys, IEnumerable<string>? remove = null, IEnumerable<(string Name, string File)>? add = null, string? stubs = null, bool addMissing = true, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("weapons.mutate", new Dictionary<string, object>
		{
			["source"] = source,
			["out"] = outPath,
			["keys"] = keys,
			["remove"] = remove?.ToList(),
			["add"] = Files(add),
			["stubs"] = stubs,
			["add_missing"] = addMissing
		}, null, ct);
	}

	public static Task<MgCoreResult> WeaponsSelected(this MgCore core, string template, string outPath, string keys, IEnumerable<(string Name, string File)> guns, string? stubs = null, bool addStubs = true, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("weapons.selected", new Dictionary<string, object>
		{
			["template"] = template,
			["out"] = outPath,
			["keys"] = keys,
			["guns"] = Files(guns),
			["stubs"] = stubs,
			["add_stubs"] = addStubs
		}, null, ct);
	}

	public static Task<MgCoreResult> WeaponsDlcRebuild(this MgCore core, string template, string target, string keys, IEnumerable<(string Name, string File)>? children = null, string? backup = null, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("weapons.dlc_rebuild", new Dictionary<string, object>
		{
			["template"] = template,
			["target"] = target,
			["keys"] = keys,
			["children"] = Files(children),
			["backup"] = backup
		}, null, ct);
	}

	public static Task<MgCoreResult> WeaponsDlcUndo(this MgCore core, string target, string? backup = null, CancellationToken ct = default(CancellationToken))
	{
		return core.RunAsync("weapons.dlc_undo", new Dictionary<string, object>
		{
			["target"] = target,
			["backup"] = backup
		}, null, ct);
	}
}
