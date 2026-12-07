using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using MiamiGraphics.Bridge;
using MiamiGraphics.Core.GameCrash;
using MiamiGraphics.Core.HotSwap;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;
using MiamiGraphics.Shell.Services;
using Microsoft.Web.WebView2.Core;

namespace MiamiGraphics.Shell.Bridge;

internal sealed class WebViewBridgeHost
{
	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true
	};

	private readonly CoreWebView2 _webView;

	private readonly IAppBridge _bridge;

	private readonly Dictionary<string, Func<JsonElement?, Task<object?>>> _handlers;

	private static readonly HashSet<string> CriticalCommands = new HashSet<string>(StringComparer.Ordinal)
	{
		"backupRunFull", "backupRestoreClean", "backupRestoreSnapshot", "rollbackReturnPrepare", "rollbackReturnApply", "adminQueueRun", "adminInject", "adminInjectFromCatalog", "adminRestoreCleanUpdate", "reduxInstall",
		"svoyReduxInstall", "reduxInstallForceClean", "reduxInstallPreserve", "reduxInstallCancel", "reduxApplyArmorSwap", "reduxClearArmor", "reduxUninstall", "reduxUninstallForceClean", "reduxUninstallPreserve", "reduxCustomizeApply",
		"armorInstallStandalone", "armorLibraryInstall", "adminArmorInstallLocalRpf", "armorWorkInstall", "armorCommunityInstall", "armorTypeInstall", "armorTypeRollback", "gunpackInstallAll", "gunpackInstallSelected", "gunpackUninstall",
		"selectedGunsInstall", "selectedGunsRemove", "selectedGunsRebuild", "selectedGunsUninstallAll", "customGunInstall", "workshopApplyToGame", "customSkinRemove", "userGunpackInstall", "weaponDefaultsSet", "ambientMixApply",
		"ambientMixRemove", "ambientReplaceApply", "ambientWorkApply", "hntCodeApply", "reduxApplyMinimap", "timecycleInstall", "timecycleRestoreVanilla", "fxInstall", "fxRestore", "fxMixInstall",
		"arenaInstall", "arenaRestore", "mappingInstallRedux", "mappingInstallVanilla", "mappingRemove", "mappingWorkInstall", "treesInstall", "treesRestore", "roadsInstall", "roadsRestore",
		"customRoadsInstall", "customRoadsRestore", "graphicsModRestore", "minimapSetRangeRings", "minimapRestoreVanilla", "minimapLayoutApply", "minimapLayoutApplyCustom", "minimapApplyTweaks", "minimapMarkersToolApply", "minimapInstallFont",
		"minimapRestoreFont", "hotSwapSetEnabled", "hotSwapArmNow", "hotSwapDisarmNow", "hotSwapRebuild", "factoryResetAndRestart", "launcherUninstall", "setGtaPathOverride", "clearGtaPathOverride", "otherSetZalazy",
		"otherSetZapretki", "otherRemoveForeignOverlay", "otherSetFastJoin", "otherSetGreenZone", "otherSetMcl", "otherSetGpsRoutes", "otherRemoveForeignGpsRoutes", "otherSetCaptZones", "otherRemoveForeignCaptZones", "captZonesEditorApply",
		"otherSetMatkaZones", "scheduleApply", "scheduleRemove", "climbsApply", "climbsRemove", "timecycleStudioApply", "timecycleStudioRemove", "otherSetTweak", "otherRemoveForeignTweak", "arenaApply",
		"arenaRemove", "billboardsApply", "billboardsRemove", "vegetationApply", "vegetationRemove", "clothingApply", "clothingRemoveAll", "clothingWorkDelete", "clothingWorkSetTexture", "clothingWorkSetColours",
		"clothingWorkSetArms", "clothingWorkSwap", "clothingEditSave", "clothingHairSquashSet", "gameFontsInstall", "gameFontsRestore", "overlaySetTexture", "overlayDelete", "overlayApply", "overlaySwap",
		"overlayRemoveAll", "animSave", "animDelete", "animApply", "animRemoveAll", "otherSetNoDirt", "flagsInstall", "flagsRemove", "gasSignsInstall", "gasSignsRemove",
		"worldLookInstall", "worldLookRemove", "reduxMclChoose", "otherSetMiamiOpt", "optReduxInstall", "optReduxRemove", "optMyInstall", "optMyRemove", "waterEdApply", "waterEdRemove",
		"waterEdVanilla", "otherSetMiamiOptPrefs", "otherSetCarLogos", "otherSetProstrel", "prostrelSetLook", "wheelSmokeLookApply", "otherSetRukzak", "otherApplyBackpack", "otherSetSmoke", "otherSetTracerOwn",
		"otherSetNoTracer", "otherSetTracerStudio", "fxWorkshopApply", "fxWorkshopRemove", "fxWorkshopHeal", "hudTargetHpApply", "hudKillMarkApply", "bigMapInstall", "bigMapUninstall", "mapCreatorInstall",
		"improvementInstall", "improvementRemove", "reduxApplyReticle", "reticleApplyCustom", "reduxResetCustomization", "componentRestoreStock", "soundPackInstall", "soundPackUninstall", "gunSoundApply", "gunSoundRemove",
		"gunSoundPackInstall", "gunSoundSfxApply", "gunSoundSfxRemove", "hitSoundsApply", "hitSoundsRemove", "gtaPresetApply", "gtaPresetApplyEdited", "gtaSettingsApplyFromUrl", "gtaSettingsWrite", "gtaCustomSettingApply",
		"gtaSettingsResetToStock", "gtaSettingsRestoreOwn", "optimizationApply", "legitCheckRedux", "legitCheckUpdateRpf"
	};

	private static readonly HashSet<string> SettingsXmlCommands = new HashSet<string>(StringComparer.Ordinal) { "gtaPresetApply", "gtaPresetApplyEdited", "gtaSettingsApplyFromUrl", "gtaSettingsWrite", "gtaCustomSettingApply", "gtaSettingsResetToStock", "gtaSettingsRestoreOwn", "optimizationApply" };

	private static readonly HashSet<string> MaintenanceCommands = new HashSet<string>(StringComparer.Ordinal);

	private static readonly bool CoreFallbackNotices = false;

	private static int _untrustedSourceLogged;

	private static readonly JsonSerializerOptions GunSoundMixJson = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	private void AddBinaryChannelHandlers(Dictionary<string, Func<JsonElement?, Task<object?>>> handlers)
	{
		handlers["bridgeResourcesRelease"] = (JsonElement? payload) =>
		{
			List<string> list = new List<string>();
			if (payload.HasValue)
			{
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty("urls", out var value) && value.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in value.EnumerateArray())
					{
						if (item.ValueKind == JsonValueKind.String)
						{
							list.Add(item.GetString());
						}
					}
				}
			}
			return Task.FromResult((object)BridgeResources.Release(list));
		};
		handlers["fileToBridgeUrl"] = async (JsonElement? payload) =>
		{
			object obj;
			if (payload.HasValue)
			{
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty("path", out var value))
				{
					obj = value.GetString();
					goto IL_0052;
				}
			}
			obj = null;
			goto IL_0052;
			IL_0052:
			string text = (string)obj;
			if (string.IsNullOrEmpty(text) || !(_bridge is AppBridge appBridge))
			{
				return (object?)null;
			}
			return await appBridge.FileToBridgeUrlAsync(text);
		};
		handlers["bridgeStats"] = (JsonElement? payload) =>
		{
			List<BridgeStats.Row> commands = BridgeStats.Snapshot();
			BridgeResources.Stats stats = BridgeResources.GetStats();
			if (payload.HasValue)
			{
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty("reset", out var value) && value.ValueKind == JsonValueKind.True)
				{
					BridgeStats.Reset();
				}
			}
			return Task.FromResult((object)new
			{
				commands = commands,
				store = stats
			});
		};
	}

	private static string? Opt(JsonElement? payload, string name)
	{
		if (!payload.HasValue || !payload.GetValueOrDefault().TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	private static int? OptInt(JsonElement? payload, string name)
	{
		if (!payload.HasValue || !payload.GetValueOrDefault().TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var value2))
		{
			return null;
		}
		return value2;
	}

	private static double? MinimapScaleArg(JsonElement payload, string name)
	{
		if (!payload.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var value2) || !double.IsFinite(value2) || !(value2 > 0.0))
		{
			return null;
		}
		return value2;
	}

	private static ArmorWorkPatchDto ArmorWorkPatchFrom(JsonElement? payload)
	{
		JsonElement? payload2 = ((payload.HasValue && payload.GetValueOrDefault().TryGetProperty("patch", out var value) && value.ValueKind == JsonValueKind.Object) ? new JsonElement?(value) : payload);
		ArmorWorkColoursPatchDto colours = ((payload2.HasValue && payload2.GetValueOrDefault().TryGetProperty("colours", out var value2) && value2.ValueKind == JsonValueKind.Object) ? new ArmorWorkColoursPatchDto(Side(value2, "m"), Side(value2, "f")) : null);
		return new ArmorWorkPatchDto(Opt(payload2, "name"), OptInt(payload2, "gloss"), colours);
		static ArmorWorkColoursDto? Side(JsonElement jsonElement, string g)
		{
			if (!jsonElement.TryGetProperty(g, out var value3) || value3.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			return new ArmorWorkColoursDto(Opt(value3, "mode") ?? throw new ArgumentException("patch.colours." + g + ".mode required"), OptInt(value3, "one").GetValueOrDefault());
		}
	}

	private static ArmorEditPayloadDto? ArmorEditPayloadFrom(JsonElement? payload)
	{
		if (!payload.HasValue || !payload.GetValueOrDefault().TryGetProperty("edit", out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		Dictionary<string, string> images = ((value.TryGetProperty("images", out var value2) && value2.ValueKind == JsonValueKind.Object) ? (from x in value2.EnumerateObject()
			where x.Value.ValueKind == JsonValueKind.String
			select x).ToDictionary((JsonProperty x) => x.Name, (JsonProperty x) => x.Value.GetString() ?? "") : new Dictionary<string, string>());
		return new ArmorEditPayloadDto(Opt(value, "json") ?? throw new ArgumentException("edit.json required"), Opt(value, "basePng") ?? throw new ArgumentException("edit.basePng required"), Opt(value, "paintGz"), images);
	}

	private static bool? OptionalBool(JsonElement? payload, string name)
	{
		if (payload.HasValue && payload.GetValueOrDefault().TryGetProperty(name, out var value))
		{
			return value.ValueKind switch
			{
				JsonValueKind.True => (bool?)true, 
				JsonValueKind.False => false, 
				_ => null, 
			};
		}
		return null;
	}

	public WebViewBridgeHost(CoreWebView2 webView, IAppBridge bridge)
	{
		_webView = webView;
		_bridge = bridge;
		if (bridge is AppBridge appBridge)
		{
			appBridge.AttachEventEmitter(EmitEvent);
		}
		CoreFallback.Noticed += OnCoreFallback;
		_handlers = BuildHandlers();
		AddStockResetHandlers(_handlers);
		AddBinaryChannelHandlers(_handlers);
		AddInteriorHandlers(_handlers);
		AddGameBackupHandlers(_handlers);
		AddUpdateRpfCompactHandlers(_handlers);
		_webView.WebMessageReceived += OnWebMessageReceived;
	}

	private void OnCoreFallback(CoreFallback.Notice n)
	{
		if (CoreFallbackNotices)
		{
			EmitEvent("core:fallback", new
			{
				area = n.Area,
				group = n.Group,
				op = n.Op,
				key = n.Key,
				message = n.Message
			});
		}
	}

	internal async Task<string> ReadDesktopHistoryAsync()
	{
		var dispatcher = Application.Current.Dispatcher;
		Task<string> operation = await dispatcher.InvokeAsync(() => _webView.ExecuteScriptAsync("localStorage.getItem('mg.redux.installHistory.v1')"));
		return await operation.ConfigureAwait(false);
	}

	internal event Action<string>? AdditionalEvent;

	private void EmitEvent(string eventName, object? payload)
	{
		string json = JsonSerializer.Serialize(new
		{
			kind = "event",
			name = eventName,
			data = payload
		}, JsonOptions);
		PostJsonOnUiThread(json);
		var listeners = AdditionalEvent;
		if (listeners != null)
		{
			foreach (Action<string> listener in listeners.GetInvocationList())
			{
				try { listener(json); } catch { }
			}
		}
	}

	private void PostJsonOnUiThread(string json)
	{
		Dispatcher dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess())
		{
			try
			{
				_webView.PostWebMessageAsJson(json);
				return;
			}
			catch (Exception)
			{
				return;
			}
		}
		dispatcher.BeginInvoke((Action)(() =>
		{
			try
			{
				_webView.PostWebMessageAsJson(json);
			}
			catch (Exception)
			{
			}
		}));
	}

	private Dictionary<string, Func<JsonElement?, Task<object?>>> BuildHandlers()
	{
		Func<JsonElement?, Task<object>> value = (JsonElement? _) =>
		{
			throw new NotImplementedException("Not implemented yet");
		};
		Func<Func<IFxWorkshopBridge, Task<object?>>, Task<object?>> Fx = (Func<IFxWorkshopBridge, Task<object?>> f) =>
		{
			if (!(_bridge is IFxWorkshopBridge arg))
			{
				throw new NotSupportedException("fx workshop");
			}
			return f(arg);
		};
		Func<Func<IArmorEditorBridge, Task<object?>>, Task<object?>> Armor = (Func<IArmorEditorBridge, Task<object?>> f) =>
		{
			if (!(_bridge is IArmorEditorBridge arg))
			{
				throw new NotSupportedException("armor editor");
			}
			return f(arg);
		};
		Func<Func<IMyOptBridge, Task<object?>>, Task<object?>> My = (Func<IMyOptBridge, Task<object?>> f) =>
		{
			if (!(_bridge is IMyOptBridge arg))
			{
				throw new NotSupportedException("my optimization");
			}
			return f(arg);
		};
		Func<Func<IGtaCopiesBridge, Task<object?>>, Task<object?>> Copies = (Func<IGtaCopiesBridge, Task<object?>> f) =>
		{
			if (!(_bridge is IGtaCopiesBridge arg))
			{
				throw new NotSupportedException("gta copies");
			}
			return f(arg);
		};
		Func<Func<IHudElementsBridge, Task<object?>>, Task<object?>> Hud = (Func<IHudElementsBridge, Task<object?>> f) =>
		{
			if (!(_bridge is IHudElementsBridge arg))
			{
				throw new NotSupportedException("hud elements");
			}
			return f(arg);
		};
		Func<Func<IWaterEditorBridge, Task<object?>>, Task<object?>> Water = (Func<IWaterEditorBridge, Task<object?>> f) =>
		{
			if (!(_bridge is IWaterEditorBridge arg))
			{
				throw new NotSupportedException("water editor");
			}
			return f(arg);
		};
		Func<Func<IWorldLookBridge, Task<object?>>, Task<object?>> World = (Func<IWorldLookBridge, Task<object?>> f) =>
		{
			if (!(_bridge is IWorldLookBridge arg))
			{
				throw new NotSupportedException("world look");
			}
			return f(arg);
		};
		Func<Func<IOptLayersBridge, Task<object?>>, Task<object?>> Layers = (Func<IOptLayersBridge, Task<object?>> f) =>
		{
			if (!(_bridge is IOptLayersBridge arg))
			{
				throw new NotSupportedException("optimization layers");
			}
			return f(arg);
		};
		return new Dictionary<string, Func<JsonElement?, Task<object>>>(StringComparer.Ordinal)
		{
			["getSystemInfo"] = async (JsonElement? _) => await _bridge.GetSystemInfoAsync(),
			["getAppVersion"] = async (JsonElement? _) => await _bridge.GetAppVersionAsync(),
			["pcDiagReport"] = async (JsonElement? _) => await _bridge.PcDiagReportAsync(),
			["coreReduxStatus"] = async (JsonElement? _) => await _bridge.CoreReduxStatusAsync(),
			["coreReduxSetEnabled"] = async (JsonElement? payload) => await _bridge.CoreReduxSetEnabledAsync(OptionalBool(payload, "enabled") ?? true),
			["pcDiagApply"] = async (JsonElement? payload) => await _bridge.PcDiagApplyAsync(payload?.GetProperty("id").GetString() ?? ""),
			["pcDiagRevert"] = async (JsonElement? payload) => await _bridge.PcDiagRevertAsync(payload?.GetProperty("id").GetString() ?? ""),
			["pcDiagJournal"] = async (JsonElement? _) => await _bridge.PcDiagJournalAsync(),
			["pcDiagTweaks"] = async (JsonElement? _) => await _bridge.PcDiagTweaksAsync(),
			["netDiagInfo"] = async (JsonElement? _) => await _bridge.NetDiagInfoAsync(),
			["netDiagPing"] = async (JsonElement? _) => await _bridge.NetDiagPingAsync(),
			["netDiagSpeed"] = async (JsonElement? _) => await _bridge.NetDiagSpeedAsync(),
			["pcDiagAi"] = async (JsonElement? payload) =>
			{
				string userId = payload?.GetProperty("userId").GetString() ?? "";
				string question = null;
				if (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("question", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					question = value2.GetString();
				}
				List<PcDiagAiMsgDto> list = null;
				if (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("history", out var value3) && value3.ValueKind == JsonValueKind.Array)
				{
					list = new List<PcDiagAiMsgDto>();
					foreach (JsonElement item in value3.EnumerateArray())
					{
						list.Add(new PcDiagAiMsgDto(item.GetProperty("role").GetString() ?? "user", item.GetProperty("text").GetString() ?? ""));
					}
				}
				return await _bridge.PcDiagAiAsync(userId, question, list);
			},
			["assistantChat"] = async (JsonElement? payload) =>
			{
				string editor = Opt(payload, "editor") ?? "";
				string editorTitle = Opt(payload, "editorTitle") ?? "";
				string message = Opt(payload, "message") ?? "";
				string lang = Opt(payload, "lang") ?? "";
				string fieldsText = Opt(payload, "fields") ?? "";
				string docJson = null;
				if (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("doc", out var value2) && value2.ValueKind == JsonValueKind.Object)
				{
					docJson = value2.GetRawText();
				}
				List<PcDiagAiMsgDto> list = null;
				if (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("history", out var value3) && value3.ValueKind == JsonValueKind.Array)
				{
					list = new List<PcDiagAiMsgDto>();
					foreach (JsonElement item2 in value3.EnumerateArray())
					{
						list.Add(new PcDiagAiMsgDto(item2.GetProperty("role").GetString() ?? "user", item2.GetProperty("text").GetString() ?? ""));
					}
				}
				return await _bridge.AssistantChatAsync(editor, editorTitle, message, list, docJson, fieldsText, lang);
			},
			["assetCacheContains"] = async (JsonElement? payload) =>
			{
				List<string> urls = (payload.HasValue ? (from e in payload.GetValueOrDefault().GetProperty("urls").EnumerateArray()
					select e.GetString() ?? string.Empty into s
					where !string.IsNullOrEmpty(s)
					select s).ToList() : null) ?? new List<string>();
				return await _bridge.AssetCacheContainsAsync(urls);
			},
			["gunpackAllGunPreviewUrls"] = async (JsonElement? _) => await _bridge.GunpackAllGunPreviewUrlsAsync(),
			["assetCachePrewarm"] = async (JsonElement? payload) =>
			{
				List<string> urls = (payload.HasValue ? (from e in payload.GetValueOrDefault().GetProperty("urls").EnumerateArray()
					select e.GetString() ?? string.Empty into s
					where !string.IsNullOrEmpty(s)
					select s).ToList() : null) ?? new List<string>();
				return await _bridge.AssetCachePrewarmAsync(urls);
			},
			["signOut"] = async (JsonElement? _) =>
			{
				await _bridge.SignOutAsync();
				return (object?)null;
			},
			["getAppSettings"] = async (JsonElement? _) => await _bridge.GetAppSettingsAsync(),
			["saveAppSettings"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("saveAppSettings payload required");
				}
				AppSettingsDto settings = payload.Value.Deserialize<AppSettingsDto>(JsonOptions) ?? throw new ArgumentException("saveAppSettings payload could not be parsed");
				await _bridge.SaveAppSettingsAsync(settings);
				return (object?)null;
			},
			["uiLog"] = (JsonElement? payload) =>
			{
				string text = Str("scope", 40);
				FeatureLog.Write((text.Length > 0) ? ("ui " + text) : "ui", Str("message", 2000));
				return Task.FromResult<object>(null);
				string Str(string k, int max)
				{
					string text2 = ((payload.HasValue && payload.GetValueOrDefault().TryGetProperty(k, out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "") : "");
					if (text2.Length <= max)
					{
						return text2;
					}
					return text2.Substring(0, max);
				}
			},
			["setUiLanguage"] = async (JsonElement? payload) =>
			{
				string text = ((payload.HasValue && payload.GetValueOrDefault().TryGetProperty("lang", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				await _bridge.SetUiLanguageAsync(text ?? "ru");
				return (object?)null;
			},
			["setUiZoom"] = async (JsonElement? payload) =>
			{
				double factor = ((payload.HasValue && payload.GetValueOrDefault().TryGetProperty("factor", out var value2) && value2.ValueKind == JsonValueKind.Number) ? value2.GetDouble() : 1.0);
				factor = Math.Clamp(factor, 0.9, 1.1);
				Dispatcher dispatcher = Application.Current?.Dispatcher;
				if (dispatcher != null)
				{
					await dispatcher.InvokeAsync(() =>
					{
						if (Application.Current?.MainWindow is MainWindow mainWindow && Math.Abs(mainWindow.WebView.ZoomFactor - factor) > 0.001)
						{
							mainWindow.WebView.ZoomFactor = factor;
						}
					});
				}
				return (object?)null;
			},
			["windowMinimize"] = async (JsonElement? _) =>
			{
				await _bridge.WindowMinimizeAsync();
				return (object?)null;
			},
			["windowMaximize"] = async (JsonElement? _) =>
			{
				await _bridge.WindowMaximizeAsync();
				return (object?)null;
			},
			["windowClose"] = async (JsonElement? _) =>
			{
				await _bridge.WindowCloseAsync();
				return (object?)null;
			},
			["windowSetFullscreen"] = async (JsonElement? payload) =>
			{
				bool flag = payload.HasValue && payload.GetValueOrDefault().TryGetProperty("on", out var value2) && value2.ValueKind == JsonValueKind.True;
				await _bridge.WindowSetFullscreenAsync(flag);
				return (object?)null;
			},
			["windowStartDrag"] = async (JsonElement? _) =>
			{
				await _bridge.WindowStartDragAsync();
				return (object?)null;
			},
			["openFolderDialog"] = async (JsonElement? _) => await _bridge.OpenFolderDialogAsync(),
			["cacheSettingsGet"] = async (JsonElement? _) => await _bridge.CacheSettingsGetAsync(),
			["cacheSettingsSet"] = async (JsonElement? payload) =>
			{
				bool enabled = payload?.GetProperty("enabled").GetBoolean() ?? true;
				string rootOverride = ((payload.HasValue && payload.Value.TryGetProperty("rootOverride", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				return await _bridge.CacheSettingsSetAsync(enabled, rootOverride);
			},
			["cacheLimitSet"] = async (JsonElement? payload) =>
			{
				long limitBytes = payload?.GetProperty("limitBytes").GetInt64() ?? 0;
				return await _bridge.CacheLimitSetAsync(limitBytes);
			},
			["cacheCleanupNow"] = async (JsonElement? _) => await _bridge.CacheCleanupNowAsync(),
			["dataRootMove"] = async (JsonElement? payload) =>
			{
				string targetDir = payload?.GetProperty("targetDir").GetString() ?? string.Empty;
				return await _bridge.DataRootMoveAsync(targetDir);
			},
			["dataRootMoveCancel"] = async (JsonElement? _) =>
			{
				await _bridge.DataRootMoveCancelAsync();
				return (object?)null;
			},
			["openLogsFolder"] = async (JsonElement? _) =>
			{
				await _bridge.OpenLogsFolderAsync();
				return (object?)null;
			},
			["supportLogsCollect"] = async (JsonElement? _) => await _bridge.SupportLogsCollectAsync(),
			["validateGtaPath"] = async (JsonElement? payload) =>
			{
				string path = payload?.GetProperty("path").GetString() ?? string.Empty;
				return await _bridge.ValidateGtaPathAsync(path);
			},
			["getGtaPathInfo"] = async (JsonElement? _) => await _bridge.GetGtaPathInfoAsync(),
			["getGtaCopies"] = (JsonElement? _) => Copies(async (IGtaCopiesBridge gc) => await gc.GetGtaCopiesAsync()),
			["setGtaPathOverride"] = async (JsonElement? payload) =>
			{
				string gtaPathOverrideAsync = payload?.GetProperty("path").GetString() ?? string.Empty;
				return await _bridge.SetGtaPathOverrideAsync(gtaPathOverrideAsync);
			},
			["clearGtaPathOverride"] = async (JsonElement? _) => await _bridge.ClearGtaPathOverrideAsync(),
			["getPlayServer"] = async (JsonElement? _) => await _bridge.GetPlayServerAsync(),
			["setPlayServer"] = async (JsonElement? payload) =>
			{
				string server = ((payload.HasValue && payload.Value.TryGetProperty("server", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				bool relocate = !payload.HasValue || !payload.Value.TryGetProperty("relocate", out var value3) || value3.ValueKind != JsonValueKind.False;
				return await _bridge.SetPlayServerAsync(server, relocate);
			},
			["scanGunpackBatchFolder"] = async (JsonElement? payload) =>
			{
				string parentPath = payload?.GetProperty("parentPath").GetString() ?? string.Empty;
				return await _bridge.ScanGunpackBatchFolderAsync(parentPath);
			},
			["authenticateUser"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("authenticateUser payload required");
				}
				JsonElement value2 = payload.Value;
				string login = value2.GetProperty("login").GetString() ?? string.Empty;
				string password = value2.GetProperty("password").GetString() ?? string.Empty;
				string totp = null;
				if (value2.TryGetProperty("totp", out var value3) && value3.ValueKind != JsonValueKind.Null)
				{
					totp = value3.GetString();
				}
				return await _bridge.AuthenticateUserAsync(login, password, totp);
			},
			["getServerStatus"] = async (JsonElement? _) => await _bridge.GetServerStatusAsync(),
			["forceExit"] = (JsonElement? _) =>
			{
				Application.Current?.Dispatcher.BeginInvoke((Action)(() =>
				{
					if (Application.Current?.MainWindow is MainWindow mainWindow)
					{
						mainWindow.RequestForceExit();
					}
				}));
				return Task.FromResult<object>(null);
			},
			["appUpdateCheck"] = async (JsonElement? _) => await _bridge.AppUpdateCheckAsync(),
			["appUpdateInstall"] = async (JsonElement? payload) =>
			{
				string version = payload?.GetProperty("version").GetString() ?? throw new ArgumentException("version required");
				return await _bridge.AppUpdateInstallAsync(version);
			},
			["requestPasswordReset"] = async (JsonElement? payload) =>
			{
				string email = payload?.GetProperty("email").GetString() ?? throw new ArgumentException("email required");
				await _bridge.RequestPasswordResetAsync(email);
				return (object?)null;
			},
			["consumePasswordReset"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("consumePasswordReset payload required");
				}
				JsonElement value2 = payload.Value;
				string code = value2.GetProperty("code").GetString() ?? throw new ArgumentException("code required");
				string newPassword = value2.GetProperty("newPassword").GetString() ?? throw new ArgumentException("newPassword required");
				await _bridge.ConsumePasswordResetAsync(code, newPassword);
				return (object?)null;
			},
			["getUserProfile"] = async (JsonElement? payload) =>
			{
				string userId = payload?.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				return await _bridge.GetUserProfileAsync(userId);
			},
			["updateUserProfile"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("updateUserProfile payload required");
				}
				JsonElement value2 = payload.Value;
				string userId = value2.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				string username = value2.GetProperty("username").GetString() ?? throw new ArgumentException("username required");
				string avatarUrl = null;
				if (value2.TryGetProperty("avatarUrl", out var value3) && value3.ValueKind != JsonValueKind.Null)
				{
					avatarUrl = value3.GetString();
				}
				return await _bridge.UpdateUserProfileAsync(userId, username, avatarUrl);
			},
			["uploadAvatar"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("uploadAvatar payload required");
				}
				JsonElement value2 = payload.Value;
				string userId = value2.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				string localPath = value2.GetProperty("localPath").GetString() ?? throw new ArgumentException("localPath required");
				return await _bridge.UploadAvatarAsync(userId, localPath);
			},
			["installHistoryList"] = async (JsonElement? payload) =>
			{
				string userId = payload?.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				return await _bridge.InstallHistoryListAsync(userId);
			},
			["installRecord"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("installRecord payload required");
				}
				JsonElement value2 = payload.Value;
				string userId = value2.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				string reduxId = value2.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				string name = value2.GetProperty("name").GetString() ?? string.Empty;
				string author = value2.GetProperty("author").GetString() ?? string.Empty;
				string previewUrl = null;
				if (value2.TryGetProperty("previewUrl", out var value3) && value3.ValueKind != JsonValueKind.Null)
				{
					previewUrl = value3.GetString();
				}
				return await _bridge.InstallRecordAsync(userId, reduxId, name, author, previewUrl);
			},
			["registerRequest"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("registerRequest payload required");
				}
				JsonElement value2 = payload.Value;
				string email = value2.GetProperty("email").GetString() ?? string.Empty;
				string username = value2.GetProperty("username").GetString() ?? string.Empty;
				string password = value2.GetProperty("password").GetString() ?? string.Empty;
				await _bridge.RegisterRequestAsync(email, username, password);
				return (object?)null;
			},
			["registerConfirm"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("registerConfirm payload required");
				}
				JsonElement value2 = payload.Value;
				string email = value2.GetProperty("email").GetString() ?? string.Empty;
				string code = value2.GetProperty("code").GetString() ?? string.Empty;
				return await _bridge.RegisterConfirmAsync(email, code);
			},
			["registerCodesRequired"] = async (JsonElement? _) => await _bridge.RegisterCodesRequiredAsync(),
			["modmakersList"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = default;
				string q = ((payload?.TryGetProperty("q", out value2) ?? false) ? value2.GetString() : null);
				return await _bridge.ModmakersListAsync(q);
			},
			["modmakerDetail"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("modmakerDetail payload required");
				}
				return await _bridge.ModmakerDetailAsync(payload.Value.GetProperty("code").GetString() ?? string.Empty);
			},
			["modmakerFollow"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("modmakerFollow payload required");
				}
				JsonElement value2 = payload.Value;
				JsonElement value3;
				return await _bridge.ModmakerFollowAsync(value2.GetProperty("code").GetString() ?? string.Empty, !value2.TryGetProperty("on", out value3) || value3.GetBoolean());
			},
			["modmakerFeed"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = default;
				return await _bridge.ModmakerFeedAsync((payload?.TryGetProperty("notify", out value2) ?? false) && value2.GetBoolean());
			},
			["modmakerMap"] = async (JsonElement? _) => await _bridge.ModmakerMapAsync(),
			["modmakerCanEdit"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("modmakerCanEdit payload required");
				}
				return await _bridge.ModmakerCanEditAsync(payload.Value.GetProperty("code").GetString() ?? string.Empty);
			},
			["installerPromo"] = async (JsonElement? _) => await _bridge.InstallerPromoAsync(),
			["checkPromo"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("checkPromo payload required");
				}
				string code = payload.Value.GetProperty("code").GetString() ?? string.Empty;
				return await _bridge.CheckPromoAsync(code);
			},
			["attachReferral"] = async (JsonElement? payload) =>
			{
				string code = ((!payload.HasValue) ? string.Empty : (payload.Value.TryGetProperty("code", out var value2) ? (value2.GetString() ?? string.Empty) : string.Empty));
				return await _bridge.AttachReferralAsync(code);
			},
			["discordInviteSeen"] = async (JsonElement? _) => await _bridge.DiscordInviteSeenAsync(),
			["discordInviteMarkSeen"] = async (JsonElement? _) => await _bridge.DiscordInviteMarkSeenAsync(),
			["betaCodeCheck"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("betaCodeCheck payload required");
				}
				string code = payload.Value.GetProperty("code").GetString() ?? string.Empty;
				return await _bridge.BetaCodeCheckAsync(code);
			},
			["betaRedeem"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("betaRedeem payload required");
				}
				string code = payload.Value.GetProperty("code").GetString() ?? string.Empty;
				return await _bridge.BetaRedeemAsync(code);
			},
			["betaCheck"] = async (JsonElement? _) => await _bridge.BetaCheckAsync(),
			["getBuildChannel"] = async (JsonElement? _) => await _bridge.GetBuildChannelAsync(),
			["getGameOwner"] = async (JsonElement? _) => await _bridge.GetGameOwnerAsync(),
			["openOtherBranch"] = async (JsonElement? _) => await _bridge.OpenOtherBranchAsync(),
			["userBuildsCopyFromOtherBranch"] = async (JsonElement? payload) =>
			{
				string authorUserId = payload?.GetProperty("authorUserId").GetString() ?? throw new ArgumentException("authorUserId required");
				return await _bridge.UserBuildsCopyFromOtherBranchAsync(authorUserId);
			},
			["testerGate"] = async (JsonElement? _) => await _bridge.TesterGateCheckAsync(),
			["testerRedeem"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("testerRedeem payload required");
				}
				string code = payload.Value.GetProperty("code").GetString() ?? string.Empty;
				return await _bridge.TesterRedeemAsync(code);
			},
			["sessionCheck"] = async (JsonElement? _) => await _bridge.SessionCheckAsync(),
			["betaEnabled"] = async (JsonElement? _) => await _bridge.BetaEnabledAsync(),
			["announcementsActive"] = async (JsonElement? _) => await _bridge.AnnouncementsActiveAsync(),
			["activityLog"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("activityLog payload required");
				}
				string eventType = payload.Value.GetProperty("eventType").GetString() ?? string.Empty;
				string detail = (payload.Value.TryGetProperty("detail", out var value2) ? (value2.GetString() ?? string.Empty) : string.Empty);
				string itemId = (payload.Value.TryGetProperty("itemId", out var value3) ? value3.GetString() : null);
				return await _bridge.ActivityLogAsync(eventType, detail, itemId);
			},
			["patronRequestSubmit"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("patronRequestSubmit payload required");
				}
				string discord = (payload.Value.TryGetProperty("discord", out var value2) ? (value2.GetString() ?? string.Empty) : string.Empty);
				string variant = (payload.Value.TryGetProperty("variant", out var value3) ? value3.GetString() : null);
				return await _bridge.PatronRequestSubmitAsync(discord, variant);
			},
			["patronStatus"] = async (JsonElement? _) => await _bridge.PatronStatusAsync(),
			["partnerHiddenSet"] = (JsonElement? _partnerPayload) =>
			{
				PartnerPrefs.SetNovaHidden(_partnerPayload.HasValue && _partnerPayload.GetValueOrDefault().TryGetProperty("hidden", out var value2) && value2.ValueKind == JsonValueKind.True);
				return Task.FromResult((object)PartnerPrefs.NovaHidden);
			},
			["recGet"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("recGet payload required");
				}
				string surface = Opt(payload, "surface") ?? throw new ArgumentException("surface required");
				string[] exclude = null;
				if (payload.Value.TryGetProperty("exclude", out var value2) && value2.ValueKind == JsonValueKind.Array)
				{
					exclude = (from x in value2.EnumerateArray()
						where x.ValueKind == JsonValueKind.String
						select x.GetString()).ToArray();
				}
				int limit = ((payload.Value.TryGetProperty("limit", out var value3) && value3.ValueKind == JsonValueKind.Number && value3.TryGetInt32(out var value4)) ? value4 : 0);
				return await _bridge.RecGetAsync(surface, Opt(payload, "ctx"), exclude, limit);
			},
			["recLog"] = async (JsonElement? payload) =>
			{
				if (payload.HasValue)
				{
					await _bridge.RecLogAsync(payload.Value);
				}
				return (object?)null;
			},
			["recPrefsSet"] = async (JsonElement? payload) => await _bridge.RecPrefsSetAsync(OptionalBool(payload, "personalized"), Opt(payload, "server")),
			["changePasswordRequest"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("changePasswordRequest payload required");
				}
				JsonElement value2 = payload.Value;
				string userId = value2.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				string oldPassword = value2.GetProperty("oldPassword").GetString() ?? throw new ArgumentException("oldPassword required");
				string newPassword = value2.GetProperty("newPassword").GetString() ?? throw new ArgumentException("newPassword required");
				await _bridge.ChangePasswordRequestAsync(userId, oldPassword, newPassword);
				return (object?)null;
			},
			["changePasswordConfirm"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("changePasswordConfirm payload required");
				}
				JsonElement value2 = payload.Value;
				string userId = value2.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				string code = value2.GetProperty("code").GetString() ?? throw new ArgumentException("code required");
				await _bridge.ChangePasswordConfirmAsync(userId, code);
				return (object?)null;
			},
			["changeEmailRequest"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("changeEmailRequest payload required");
				}
				JsonElement value2 = payload.Value;
				string userId = value2.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				string currentPassword = value2.GetProperty("currentPassword").GetString() ?? throw new ArgumentException("currentPassword required");
				string newEmail = value2.GetProperty("newEmail").GetString() ?? throw new ArgumentException("newEmail required");
				await _bridge.ChangeEmailRequestAsync(userId, currentPassword, newEmail);
				return (object?)null;
			},
			["changeEmailConfirm"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("changeEmailConfirm payload required");
				}
				JsonElement value2 = payload.Value;
				string userId = value2.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				string code = value2.GetProperty("code").GetString() ?? throw new ArgumentException("code required");
				return await _bridge.ChangeEmailConfirmAsync(userId, code);
			},
			["backupGetStatus"] = async (JsonElement? _) => await _bridge.BackupGetStatusAsync(),
			["backupRunFull"] = async (JsonElement? _) => await _bridge.BackupRunFullAsync(),
			["backupCancel"] = async (JsonElement? _) => await _bridge.BackupCancelAsync(),
			["backupRestoreClean"] = async (JsonElement? _) => await _bridge.BackupRestoreCleanAsync(),
			["rollbackReturnPrepare"] = async (JsonElement? payload) => await _bridge.RollbackReturnPrepareAsync(Opt(payload, "kind") ?? "all", (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("parts", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (from x in value2.EnumerateArray()
				select x.GetString() ?? "" into x
				where x.Length > 0
				select x).ToArray() : null),
			["rollbackReturnCommit"] = async (JsonElement? _) => await _bridge.RollbackReturnCommitAsync(),
			["rollbackReturnInfo"] = async (JsonElement? _) => await _bridge.RollbackReturnInfoAsync(),
			["rollbackReturnApply"] = async (JsonElement? payload) => await _bridge.RollbackReturnApplyAsync(OptionalBool(payload, "force") == true),
			["rollbackReturnDiscard"] = async (JsonElement? _) => await _bridge.RollbackReturnDiscardAsync(),
			["backupRestoreSnapshot"] = async (JsonElement? _) => await _bridge.BackupRestoreSnapshotAsync(),
			["killProcessesByPid"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					return 0;
				}
				JsonElement property = payload.Value.GetProperty("pids");
				List<int> list = new List<int>();
				foreach (JsonElement item3 in property.EnumerateArray())
				{
					if (item3.TryGetInt32(out var value2))
					{
						list.Add(value2);
					}
				}
				return await _bridge.KillProcessesByPidAsync(list.ToArray());
			},
			["factoryResetAndRestart"] = async (JsonElement? _) =>
			{
				GpuAccelSettings.RemoveOwnedPreferences();
				await _bridge.FactoryResetAndRestartAsync();
				return (object?)null;
			},
			["launcherUninstall"] = async (JsonElement? _) =>
			{
				GpuAccelSettings.RemoveOwnedPreferences();
				await _bridge.LauncherUninstallAsync();
				return (object?)null;
			},
			["gpuAccelGet"] = (JsonElement? _) => Task.FromResult((object)GpuAccelSettings.GetInfo()),
			["gpuAccelSet"] = (JsonElement? _gpuPayload) =>
			{
				GpuAccelSettings.SetMode(Opt(_gpuPayload, "mode") ?? throw new ArgumentException("mode required"));
				return Task.FromResult((object)GpuAccelSettings.GetInfo());
			},
			["crashReport"] = (JsonElement? payload) =>
			{
				CrashReporter.ReportJs(payload);
				return Task.FromResult<object>(null);
			},
			["crashContext"] = (JsonElement? payload) =>
			{
				CrashReporter.SetScreen(Opt(payload, "screen"));
				return Task.FromResult<object>(null);
			},
			["crashReportsGet"] = (JsonElement? _) => Task.FromResult((object)CrashReporter.GetState()),
			["crashReportsSet"] = (JsonElement? payload) => Task.FromResult((object)CrashReporter.SetEnabled(payload.HasValue && payload.GetValueOrDefault().TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True)),
			["diskGovernorGet"] = (JsonElement? _) => Task.FromResult((object)AppBridge.DiskGovernorGet()),
			["diskGovernorSet"] = (JsonElement? payload) =>
			{
				bool fast = payload.HasValue && payload.GetValueOrDefault().TryGetProperty("fastInstall", out var value2) && value2.ValueKind == JsonValueKind.True;
				return Task.Run((Func<object>)(() => AppBridge.DiskGovernorSet(fast)));
			},
			["gameCrashScan"] = async (JsonElement? payload) =>
			{
				int days = ((payload.HasValue && payload.GetValueOrDefault().TryGetProperty("days", out var value2) && value2.TryGetInt32(out var value3)) ? value3 : 7);
				if (!(_bridge is AppBridge appBridge))
				{
					throw new NotSupportedException("game crash");
				}
				return await appBridge.GameCrashScanAsync(days);
			},
			["appRestart"] = async (JsonElement? _) =>
			{
				int? browserPid = null;
				try
				{
					Dispatcher dispatcher = Application.Current?.Dispatcher;
					if (dispatcher != null)
					{
						browserPid = await dispatcher.InvokeAsync(() => (int)_webView.BrowserProcessId);
					}
				}
				catch
				{
				}
				return GpuAccelSettings.TryRestart(browserPid);
			},
			["pickLocalReticle"] = async (JsonElement? _) => await _bridge.PickLocalReticleAsync(),
			["pickLocalArmor"] = async (JsonElement? _) => await _bridge.PickLocalArmorAsync(),
			["openFileDialog"] = async (JsonElement? payload) =>
			{
				string filterDescription = payload?.GetProperty("filterDescription").GetString();
				string filterPattern = payload?.GetProperty("filterPattern").GetString();
				return await _bridge.OpenFileDialogAsync(filterDescription, filterPattern);
			},
			["openFileDialogMulti"] = async (JsonElement? payload) =>
			{
				string filterDescription = payload?.GetProperty("filterDescription").GetString();
				string filterPattern = payload?.GetProperty("filterPattern").GetString();
				return await _bridge.OpenFileDialogMultiAsync(filterDescription, filterPattern);
			},
			["saveImageFile"] = async (JsonElement? payload) =>
			{
				string suggestedName = payload?.GetProperty("name").GetString() ?? "picture.png";
				string @base = payload?.GetProperty("base64").GetString() ?? "";
				return await _bridge.SaveImageFileAsync(suggestedName, @base);
			},
			["reduxShipsIndex"] = async (JsonElement? _) => await _bridge.ReduxShipsIndexAsync(),
			["arenaInstall"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string donorReduxId = payload.Value.GetProperty("donorReduxId").GetString() ?? throw new ArgumentException("donorReduxId required");
				string displayName = ((payload.Value.TryGetProperty("displayName", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				string donorVersionId = ((payload.Value.TryGetProperty("donorVersionId", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				return await _bridge.ArenaInstallAsync(donorReduxId, displayName, donorVersionId);
			},
			["getCurrentArenaInfo"] = async (JsonElement? _) => await _bridge.GetCurrentArenaInfoAsync(),
			["mappingState"] = async (JsonElement? _) => await _bridge.MappingStateAsync(),
			["mappingInstallRedux"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				return await _bridge.MappingInstallReduxAsync(S("loc") ?? throw new ArgumentException("loc required"), S("reduxId") ?? throw new ArgumentException("reduxId required"), S("versionId"), S("pack") ?? throw new ArgumentException("pack required"), S("displayName"));
				string? S(string n)
				{
					if (!payload.Value.TryGetProperty(n, out var value2) || value2.ValueKind != JsonValueKind.String)
					{
						return null;
					}
					return value2.GetString();
				}
			},
			["mappingRemove"] = async (JsonElement? payload) =>
			{
				string loc = payload?.GetProperty("loc").GetString() ?? throw new ArgumentException("loc required");
				return await _bridge.MappingRemoveAsync(loc);
			},
			["mappingInstallVanilla"] = async (JsonElement? payload) =>
			{
				string loc = payload?.GetProperty("loc").GetString() ?? throw new ArgumentException("loc required");
				return await _bridge.MappingInstallVanillaAsync(loc);
			},
			["saveReduxTransfer"] = async (JsonElement? payload) =>
			{
				JsonElement p = payload ?? throw new ArgumentException("payload required");
				return await _bridge.SaveReduxTransferAsync(p.GetProperty("name").GetString() ?? "redux", p.GetProperty("content").GetString() ?? "", p.GetProperty("extension").GetString() ?? "");
			},
			["mappingWorksList"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				return await _bridge.MappingWorksListAsync(valueOrDefault.GetProperty("kind").GetString() ?? "", valueOrDefault.GetProperty("source").GetString() ?? "mine");
			},
			["mappingWorkGet"] = async (JsonElement? payload) => await _bridge.MappingWorkGetAsync(payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required")),
			["mappingWorkSave"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				JsonElement p = payload.GetValueOrDefault();
				if (!p.TryGetProperty("recipe", out var value2) || value2.ValueKind != JsonValueKind.Object)
				{
					throw new ArgumentException("recipe required");
				}
				JsonElement value3;
				return await _bridge.MappingWorkSaveAsync(Str("id"), Str("kind") ?? "", Str("name") ?? "", value2.Clone(), Str("coverBase64"), p.TryGetProperty("publish", out value3) && value3.ValueKind == JsonValueKind.True);
				string? Str(string k)
				{
					if (!p.TryGetProperty(k, out var value4) || value4.ValueKind != JsonValueKind.String)
					{
						return null;
					}
					return value4.GetString();
				}
			},
			["mappingDraftSave"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				if (!valueOrDefault.TryGetProperty("recipe", out var value2) || value2.ValueKind != JsonValueKind.Object)
				{
					throw new ArgumentException("recipe required");
				}
				return await _bridge.MappingDraftSaveAsync(valueOrDefault.GetProperty("kind").GetString() ?? "", value2.Clone());
			},
			["mappingDraftGet"] = async (JsonElement? payload) => await _bridge.MappingDraftGetAsync(payload?.GetProperty("kind").GetString() ?? throw new ArgumentException("kind required")),
			["mappingDraftDelete"] = async (JsonElement? payload) => await _bridge.MappingDraftDeleteAsync(payload?.GetProperty("kind").GetString() ?? throw new ArgumentException("kind required")),
			["mappingDraftsList"] = async (JsonElement? _) => await _bridge.MappingDraftsListAsync(),
			["mappingWorkPublish"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				JsonElement value2;
				return await _bridge.MappingWorkPublishAsync(valueOrDefault.GetProperty("id").GetString() ?? "", valueOrDefault.TryGetProperty("publish", out value2) && value2.ValueKind == JsonValueKind.True);
			},
			["mappingWorkDelete"] = async (JsonElement? payload) => await _bridge.MappingWorkDeleteAsync(payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required")),
			["reduxWorksList"] = async (JsonElement? payload) => await _bridge.ReduxWorksListAsync(Opt(payload, "source") ?? "mine"),
			["reduxWorkGet"] = async (JsonElement? payload) => await _bridge.ReduxWorkGetAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["reduxWorkSave"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				JsonElement value2;
				return await _bridge.ReduxWorkSaveAsync(Opt(valueOrDefault, "id"), Opt(valueOrDefault, "name") ?? "", Opt(valueOrDefault, "description"), Opt(valueOrDefault, "recipeJson") ?? throw new ArgumentException("recipeJson required"), Opt(valueOrDefault, "coverBase64"), valueOrDefault.TryGetProperty("publish", out value2) && value2.ValueKind == JsonValueKind.True);
			},
			["reduxWorkInstalled"] = async (JsonElement? payload) => await _bridge.ReduxWorkInstalledAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["svoyReduxInstall"] = async (JsonElement? payload) => await _bridge.SvoyReduxInstallAsync(Opt(payload, "recipeJson") ?? throw new ArgumentException("recipeJson required"), Opt(payload, "optionsJson")),
			["svoyReduxFinish"] = async (JsonElement? payload) => await _bridge.SvoyReduxFinishAsync(Opt(payload, "reportJson")),
			["svoyReduxInstalled"] = async (JsonElement? _) => await _bridge.SvoyReduxInstalledAsync(),
			["svoyReduxPrecheck"] = async (JsonElement? payload) => await _bridge.SvoyReduxPrecheckAsync(Opt(payload, "recipeJson") ?? throw new ArgumentException("recipeJson required")),
			["reticleWorksList"] = async (JsonElement? _) => await _bridge.ReticleWorksListAsync(),
			["reticleWorkSave"] = async (JsonElement? payload) =>
			{
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.TryGetProperty("spec", out var value2) && value2.ValueKind == JsonValueKind.Object)
					{
						ReticleSpecDto spec = JsonSerializer.Deserialize<ReticleSpecDto>(value2.GetRawText(), JsonOptions) ?? throw new ArgumentException("spec invalid");
						return await _bridge.ReticleWorkSaveAsync(Opt(valueOrDefault, "id"), Opt(valueOrDefault, "name") ?? "", spec, Opt(valueOrDefault, "sourceId"), Opt(valueOrDefault, "sourceAuthor"));
					}
				}
				throw new ArgumentException("spec required");
			},
			["reticleWorkRename"] = async (JsonElement? payload) => await _bridge.ReticleWorkRenameAsync(Opt(payload, "id") ?? throw new ArgumentException("id required"), Opt(payload, "name") ?? ""),
			["reticleWorkDelete"] = async (JsonElement? payload) => await _bridge.ReticleWorkDeleteAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["reticleWorkPublish"] = async (JsonElement? payload) => await _bridge.ReticleWorkPublishAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["reticleWorkUnpublish"] = async (JsonElement? payload) => await _bridge.ReticleWorkUnpublishAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["reticlePlayersList"] = async (JsonElement? _) => await _bridge.ReticlePlayersListAsync(),
			["climbsTemplates"] = async (JsonElement? _) => await _bridge.ClimbsTemplatesAsync(),
			["climbsPlaces"] = async (JsonElement? _) => await _bridge.ClimbsPlacesAsync(),
			["climbsState"] = async (JsonElement? _) => await _bridge.ClimbsStateAsync(),
			["climbsScenePlaces"] = async (JsonElement? _) => await _bridge.ClimbsScenePlacesAsync(),
			["climbsPlaceScene"] = async (JsonElement? payload) => await _bridge.ClimbsPlaceSceneAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["captZonesScenePlaces"] = async (JsonElement? _) => await _bridge.CaptZonesScenePlacesAsync(),
			["captZonesPlaceScene"] = async (JsonElement? payload) => await _bridge.CaptZonesPlaceSceneAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["climbsApply"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue || !payload.GetValueOrDefault().TryGetProperty("req", out var value2) || value2.ValueKind != JsonValueKind.Object)
				{
					throw new ArgumentException("req required");
				}
				ClimbsApplyRequest req = JsonSerializer.Deserialize<ClimbsApplyRequest>(value2.GetRawText(), JsonOptions) ?? throw new ArgumentException("req invalid");
				return await _bridge.ClimbsApplyAsync(req);
			},
			["climbsRemove"] = async (JsonElement? _) => await _bridge.ClimbsRemoveAsync(),
			["climbWorksList"] = async (JsonElement? _) => await _bridge.ClimbWorksListAsync(),
			["climbWorkSave"] = async (JsonElement? payload) =>
			{
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.TryGetProperty("design", out var value2) && value2.ValueKind == JsonValueKind.Object)
					{
						return await _bridge.ClimbWorkSaveAsync(Opt(valueOrDefault, "id"), Opt(valueOrDefault, "name") ?? "", value2, Opt(valueOrDefault, "sourceId"), Opt(valueOrDefault, "sourceAuthor"));
					}
				}
				throw new ArgumentException("design required");
			},
			["climbWorkDelete"] = async (JsonElement? payload) => await _bridge.ClimbWorkDeleteAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["climbWorkPublish"] = async (JsonElement? payload) => await _bridge.ClimbWorkPublishAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["climbWorkUnpublish"] = async (JsonElement? payload) => await _bridge.ClimbWorkUnpublishAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["climbPlayersList"] = async (JsonElement? _) => await _bridge.ClimbPlayersListAsync(),
			["climbPlayerGet"] = async (JsonElement? payload) => await _bridge.ClimbPlayerGetAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["climbPlayerInstalled"] = async (JsonElement? payload) => await _bridge.ClimbPlayerInstalledAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["reticlePlayerInstalled"] = async (JsonElement? payload) => await _bridge.ReticlePlayerInstalledAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["playerWorksList"] = async (JsonElement? payload) => await _bridge.PlayerWorksListAsync(Opt(payload, "kind") ?? throw new ArgumentException("kind required")),
			["playerWorkGet"] = async (JsonElement? payload) => await _bridge.PlayerWorkGetAsync(Opt(payload, "kind") ?? throw new ArgumentException("kind required"), Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["playerWorkPublish"] = async (JsonElement? payload) =>
			{
				string kind = Opt(payload, "kind") ?? throw new ArgumentException("kind required");
				JsonElement? jsonElement = AppBridge.ParsePlayerWorkRecipe(Opt(payload, "recipe"));
				if (!jsonElement.HasValue)
				{
					return new PlayerWorkResultDto(Ok: false, "bad_recipe", null);
				}
				JsonElement valueOrDefault = jsonElement.GetValueOrDefault();
				return await _bridge.PlayerWorkPublishAsync(kind, Opt(payload, "name") ?? "", valueOrDefault, Opt(payload, "source"));
			},
			["playerWorkUnpublish"] = async (JsonElement? payload) => await _bridge.PlayerWorkUnpublishAsync(Opt(payload, "kind") ?? throw new ArgumentException("kind required")),
			["playerWorkMine"] = async (JsonElement? payload) => await _bridge.PlayerWorkMineAsync(Opt(payload, "kind") ?? throw new ArgumentException("kind required")),
			["playerWorkInstalled"] = async (JsonElement? payload) => await _bridge.PlayerWorkInstalledAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["fxShareWorkPublish"] = async (JsonElement? payload) => await _bridge.FxShareWorkPublishAsync(Opt(payload, "kind") ?? throw new ArgumentException("kind required"), Opt(payload, "doc") ?? "", Opt(payload, "name") ?? "", Opt(payload, "source")),
			["fxShareWorkTake"] = async (JsonElement? payload) => await _bridge.FxShareWorkTakeAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["gameFontsOwnList"] = async (JsonElement? _) => await _bridge.GameFontsOwnListAsync(),
			["gameFontsOwnData"] = async (JsonElement? payload) => await _bridge.GameFontsOwnDataAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["fontWorkPublish"] = async (JsonElement? payload) => await _bridge.FontWorkPublishAsync(Opt(payload, "ownId") ?? throw new ArgumentException("ownId required"), Opt(payload, "name") ?? "", Opt(payload, "preview")),
			["fontPlayerTake"] = async (JsonElement? payload) => await _bridge.FontPlayerTakeAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["hitSoundWorkPublish"] = async (JsonElement? payload) => await _bridge.HitSoundWorkPublishAsync(Opt(payload, "name") ?? ""),
			["ambientWorkPublish"] = async (JsonElement? payload) => await _bridge.AmbientWorkPublishAsync(Opt(payload, "name") ?? ""),
			["ambientWorkApply"] = async (JsonElement? payload) => await _bridge.AmbientWorkApplyAsync(Opt(payload, "work") ?? throw new ArgumentException("work required")),
			["vegetationWorkCover"] = async (JsonElement? payload) => await _bridge.VegetationWorkCoverAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["reduxSoundPreview"] = async (JsonElement? payload) => await _bridge.ReduxSoundPreviewAsync(Opt(payload, "reduxId") ?? throw new ArgumentException("reduxId required"), Opt(payload, "weaponKey")),
			["catalogRemove"] = async (JsonElement? payload) => await _bridge.CatalogRemoveAsync(Opt(payload, "kind") ?? throw new ArgumentException("kind required"), Opt(payload, "id") ?? throw new ArgumentException("id required"), Opt(payload, "reason")),
			["catalogCommunityRestore"] = async (JsonElement? payload) => await _bridge.CatalogCommunityRestoreAsync(Opt(payload, "kind") ?? throw new ArgumentException("kind required"), Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["previewFlags"] = async (JsonElement? _) => await _bridge.PreviewFlagsAsync(),
			["adminPreviewFlagsList"] = async (JsonElement? _) => await _bridge.AdminPreviewFlagsListAsync(),
			["adminPreviewFlagSet"] = async (JsonElement? payload) =>
			{
				PreviewFlagDto flag = (payload.HasValue ? payload.GetValueOrDefault().Deserialize<PreviewFlagDto>(JsonOptions) : null) ?? throw new ArgumentException("flag required");
				await _bridge.AdminPreviewFlagSetAsync(flag);
				return (object?)null;
			},
			["adminPreviewFlagDelete"] = async (JsonElement? payload) =>
			{
				await _bridge.AdminPreviewFlagDeleteAsync(Opt(payload, "prefix") ?? throw new ArgumentException("prefix required"));
				return (object?)null;
			},
			["catalogTrashList"] = async (JsonElement? payload) => await _bridge.CatalogTrashListAsync(Opt(payload, "scope"), Opt(payload, "removedBy")),
			["catalogTrashRestore"] = async (JsonElement? payload) =>
			{
				IAppBridge bridge = _bridge;
				if (!payload.HasValue)
				{
					throw new ArgumentException("trashId required");
				}
				return await bridge.CatalogTrashRestoreAsync(payload.GetValueOrDefault().GetProperty("trashId").GetInt64());
			},
			["catalogTrashRestoreBy"] = async (JsonElement? payload) => await _bridge.CatalogTrashRestoreByAsync(Opt(payload, "removedBy") ?? throw new ArgumentException("removedBy required"), DateTime.TryParse(Opt(payload, "since"), null, DateTimeStyles.RoundtripKind, out var result) ? new DateTime?(result) : ((DateTime?)null)),
			["mappingWorkInstall"] = async (JsonElement? payload) => await _bridge.MappingWorkInstallAsync(payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required"), Opt(payload, "place")),
			["mappingTexture"] = async (JsonElement? payload) => await _bridge.MappingTextureAsync(Opt(payload, "loc") ?? "", Opt(payload, "tex") ?? "", Opt(payload, "arch")),
			["flagsState"] = async (JsonElement? payload) => await _bridge.FlagsStateAsync(OptionalBool(payload, "refresh") == true),
			["flagsSheets"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				List<string> ids = ((payload.GetValueOrDefault().TryGetProperty("ids", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (from e in value2.EnumerateArray()
					where e.ValueKind == JsonValueKind.String
					select e.GetString()).ToList() : new List<string>());
				return await _bridge.FlagsSheetsAsync(ids, Opt(payload, "size") ?? "full");
			},
			["flagsEncode"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				List<FlagEncodeItemDto> items = ((payload.GetValueOrDefault().TryGetProperty("items", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (value2.Deserialize<List<FlagEncodeItemDto>>(JsonOptions) ?? new List<FlagEncodeItemDto>()) : new List<FlagEncodeItemDto>());
				return await _bridge.FlagsEncodeAsync(items, OptionalBool(payload, "decode") == true);
			},
			["flagsInstall"] = async (JsonElement? payload) =>
			{
				FlagsInstallRequestDto req = (payload.HasValue ? payload.GetValueOrDefault().Deserialize<FlagsInstallRequestDto>(JsonOptions) : null) ?? throw new ArgumentException("payload required");
				return await _bridge.FlagsInstallAsync(req);
			},
			["flagsRemove"] = async (JsonElement? _) => await _bridge.FlagsRemoveAsync(),
			["flagsConflicts"] = async (JsonElement? _) => await _bridge.FlagsConflictsAsync(),
			["gasSignsState"] = async (JsonElement? payload) => await _bridge.GasSignsStateAsync(OptionalBool(payload, "refresh") == true),
			["gasSignsSheets"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				List<string> ids = ((payload.GetValueOrDefault().TryGetProperty("ids", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (from e in value2.EnumerateArray()
					where e.ValueKind == JsonValueKind.String
					select e.GetString()).ToList() : new List<string>());
				return await _bridge.GasSignsSheetsAsync(ids);
			},
			["gasSignsInstall"] = async (JsonElement? payload) =>
			{
				GasSignsInstallRequestDto req = (payload.HasValue ? payload.GetValueOrDefault().Deserialize<GasSignsInstallRequestDto>(JsonOptions) : null) ?? throw new ArgumentException("payload required");
				return await _bridge.GasSignsInstallAsync(req);
			},
			["gasSignsRemove"] = async (JsonElement? _) => await _bridge.GasSignsRemoveAsync(),
			["worldLookState"] = (JsonElement? payload) => World(async (IWorldLookBridge b) => await b.WorldLookStateAsync(Opt(payload, "kind") ?? "")),
			["worldLookModel"] = (JsonElement? payload) => World(async (IWorldLookBridge b) => await b.WorldLookModelAsync(Opt(payload, "kind") ?? "", Opt(payload, "target") ?? "")),
			["worldLookInstall"] = (JsonElement? payload) => World(async (IWorldLookBridge b) =>
			{
				ref JsonElement? reference = ref payload;
				return await b.WorldLookInstallAsync((reference.HasValue ? reference.GetValueOrDefault().Deserialize<WorldLookInstallRequestDto>(JsonOptions) : null) ?? throw new ArgumentException("payload required"));
			}),
			["worldLookRemove"] = (JsonElement? payload) => World(async (IWorldLookBridge b) => await b.WorldLookRemoveAsync(Opt(payload, "kind") ?? "")),
			["arenaRestore"] = async (JsonElement? _) => await _bridge.ArenaRestoreAsync(),
			["reduxVersions"] = async (JsonElement? payload) =>
			{
				string reduxId = payload?.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				return await _bridge.ReduxVersionsAsync(reduxId);
			},
			["featuredPicksList"] = async (JsonElement? _) => await _bridge.FeaturedPicksListAsync(),
			["reduxReviewsList"] = async (JsonElement? payload) =>
			{
				string reduxId = payload?.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				return await _bridge.ReduxReviewsListAsync(reduxId);
			},
			["reduxReviewSubmit"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("reduxReviewSubmit payload required");
				}
				JsonElement value2 = payload.Value;
				string reduxId = value2.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				string userId = value2.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				string username = value2.GetProperty("username").GetString() ?? string.Empty;
				string role = value2.GetProperty("role").GetString() ?? "User";
				string avatarUrl = null;
				if (value2.TryGetProperty("avatarUrl", out var value3) && value3.ValueKind != JsonValueKind.Null)
				{
					avatarUrl = value3.GetString();
				}
				int @int = value2.GetProperty("rating").GetInt32();
				string body = value2.GetProperty("body").GetString() ?? string.Empty;
				return await _bridge.ReduxReviewSubmitAsync(reduxId, userId, username, role, avatarUrl, @int, body);
			},
			["reduxReviewDelete"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("reduxReviewDelete payload required");
				}
				JsonElement value2 = payload.Value;
				string reviewId = value2.GetProperty("reviewId").GetString() ?? throw new ArgumentException("reviewId required");
				string userId = (value2.TryGetProperty("userId", out var value3) ? (value3.GetString() ?? string.Empty) : string.Empty);
				string role = (value2.TryGetProperty("role", out var value4) ? (value4.GetString() ?? "User") : "User");
				return await _bridge.ReduxReviewDeleteAsync(reviewId, userId, role);
			},
			["bigMapReviewsList"] = async (JsonElement? payload) =>
			{
				string mapId = payload?.GetProperty("mapId").GetString() ?? throw new ArgumentException("mapId required");
				return await _bridge.BigMapReviewsListAsync(mapId);
			},
			["bigMapReviewSubmit"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("bigMapReviewSubmit payload required");
				}
				JsonElement value2 = payload.Value;
				string mapId = value2.GetProperty("mapId").GetString() ?? throw new ArgumentException("mapId required");
				string userId = value2.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				string username = value2.GetProperty("username").GetString() ?? string.Empty;
				string role = value2.GetProperty("role").GetString() ?? "User";
				string avatarUrl = null;
				if (value2.TryGetProperty("avatarUrl", out var value3) && value3.ValueKind != JsonValueKind.Null)
				{
					avatarUrl = value3.GetString();
				}
				int @int = value2.GetProperty("rating").GetInt32();
				string body = value2.GetProperty("body").GetString() ?? string.Empty;
				return await _bridge.BigMapReviewSubmitAsync(mapId, userId, username, role, avatarUrl, @int, body);
			},
			["bigMapReviewDelete"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("bigMapReviewDelete payload required");
				}
				JsonElement value2 = payload.Value;
				string reviewId = value2.GetProperty("reviewId").GetString() ?? throw new ArgumentException("reviewId required");
				string userId = (value2.TryGetProperty("userId", out var value3) ? (value3.GetString() ?? string.Empty) : string.Empty);
				string role = (value2.TryGetProperty("role", out var value4) ? (value4.GetString() ?? "User") : "User");
				return await _bridge.BigMapReviewDeleteAsync(reviewId, userId, role);
			},
			["bigMapRatingsAggregate"] = async (JsonElement? _) => await _bridge.BigMapRatingsAggregateAsync(),
			["userBuildReviewsList"] = async (JsonElement? payload) =>
			{
				string buildId = payload?.GetProperty("buildId").GetString() ?? throw new ArgumentException("buildId required");
				return await _bridge.UserBuildReviewsListAsync(buildId);
			},
			["userBuildReviewSubmit"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("userBuildReviewSubmit payload required");
				}
				JsonElement value2 = payload.Value;
				string buildId = value2.GetProperty("buildId").GetString() ?? throw new ArgumentException("buildId required");
				string userId = value2.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				string username = value2.GetProperty("username").GetString() ?? string.Empty;
				string role = value2.GetProperty("role").GetString() ?? "User";
				string avatarUrl = null;
				if (value2.TryGetProperty("avatarUrl", out var value3) && value3.ValueKind != JsonValueKind.Null)
				{
					avatarUrl = value3.GetString();
				}
				int @int = value2.GetProperty("rating").GetInt32();
				string body = value2.GetProperty("body").GetString() ?? string.Empty;
				return await _bridge.UserBuildReviewSubmitAsync(buildId, userId, username, role, avatarUrl, @int, body);
			},
			["userBuildReviewDelete"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("userBuildReviewDelete payload required");
				}
				JsonElement value2 = payload.Value;
				string reviewId = value2.GetProperty("reviewId").GetString() ?? throw new ArgumentException("reviewId required");
				string userId = (value2.TryGetProperty("userId", out var value3) ? (value3.GetString() ?? string.Empty) : string.Empty);
				string role = (value2.TryGetProperty("role", out var value4) ? (value4.GetString() ?? "User") : "User");
				return await _bridge.UserBuildReviewDeleteAsync(reviewId, userId, role);
			},
			["reduxList"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = default;
				string search = ((payload?.TryGetProperty("search", out value2) ?? false) ? value2.GetString() : null);
				JsonElement value3 = default;
				string server = ((payload?.TryGetProperty("server", out value3) ?? false) ? value3.GetString() : null);
				return await _bridge.ReduxListAsync(search, server);
			},
			["reduxRatingsAggregate"] = async (JsonElement? _) => await _bridge.ReduxRatingsAggregateAsync(),
			["reduxFavoriteList"] = async (JsonElement? payload) =>
			{
				string userId = payload?.GetProperty("userId").GetString() ?? string.Empty;
				return await _bridge.ReduxFavoriteListAsync(userId);
			},
			["reduxFavoriteAdd"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = payload.Value;
				await _bridge.ReduxFavoriteAddAsync(value2.GetProperty("userId").GetString() ?? string.Empty, value2.GetProperty("reduxId").GetString() ?? string.Empty);
				return (object?)null;
			},
			["reduxFavoriteRemove"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = payload.Value;
				await _bridge.ReduxFavoriteRemoveAsync(value2.GetProperty("userId").GetString() ?? string.Empty, value2.GetProperty("reduxId").GetString() ?? string.Empty);
				return (object?)null;
			},
			["itemFavoritesList"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = payload.Value;
				return await _bridge.ItemFavoritesListAsync(value2.GetProperty("userId").GetString() ?? string.Empty, value2.GetProperty("itemType").GetString() ?? string.Empty);
			},
			["itemFavoriteAdd"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = payload.Value;
				await _bridge.ItemFavoriteAddAsync(value2.GetProperty("userId").GetString() ?? string.Empty, value2.GetProperty("itemType").GetString() ?? string.Empty, value2.GetProperty("itemId").GetString() ?? string.Empty);
				return (object?)null;
			},
			["itemFavoriteRemove"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = payload.Value;
				await _bridge.ItemFavoriteRemoveAsync(value2.GetProperty("userId").GetString() ?? string.Empty, value2.GetProperty("itemType").GetString() ?? string.Empty, value2.GetProperty("itemId").GetString() ?? string.Empty);
				return (object?)null;
			},
			["reduxIncrementDownloads"] = async (JsonElement? payload) =>
			{
				string reduxId = payload?.GetProperty("reduxId").GetString() ?? string.Empty;
				return await _bridge.ReduxIncrementDownloadsAsync(reduxId);
			},
			["reduxInstall"] = async (JsonElement? payload) =>
			{
				string reduxId = payload?.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				Guid? versionId = ParseOptionalGuid(payload, "versionId");
				return await _bridge.ReduxInstallAsync(reduxId, versionId);
			},
			["reduxInstallForceClean"] = async (JsonElement? payload) =>
			{
				string reduxId = payload?.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				Guid? versionId = ParseOptionalGuid(payload, "versionId");
				return await _bridge.ReduxInstallForceCleanAsync(reduxId, versionId);
			},
			["reduxInstallPreserve"] = async (JsonElement? payload) =>
			{
				string reduxId = payload?.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				Guid? versionId = ParseOptionalGuid(payload, "versionId");
				return await _bridge.ReduxInstallPreserveAsync(reduxId, versionId);
			},
			["reduxInstallCancel"] = async (JsonElement? _) =>
			{
				await _bridge.ReduxInstallCancelAsync();
				return (object?)null;
			},
			["installCancel"] = async (JsonElement? payload) =>
			{
				string progressId = payload?.GetProperty("progressId").GetString() ?? string.Empty;
				return await _bridge.InstallCancelAsync(progressId);
			},
			["armorInstallStandalone"] = async (JsonElement? payload) =>
			{
				string reduxId = payload?.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				Guid? versionId = ParseOptionalGuid(payload, "versionId");
				bool force = payload.Value.TryGetProperty("force", out var value2) && value2.GetBoolean();
				bool confirmWipe = payload.Value.TryGetProperty("confirmWipe", out var value3) && value3.GetBoolean();
				return await _bridge.ArmorInstallStandaloneAsync(reduxId, versionId, force, confirmWipe);
			},
			["armorLibraryList"] = async (JsonElement? _) => await _bridge.ArmorLibraryListAsync(),
			["armorLibraryListAll"] = async (JsonElement? _) => await _bridge.ArmorLibraryListAllAsync(),
			["armorLibrarySetVisibility"] = async (JsonElement? payload) =>
			{
				string armorLibraryId = payload?.GetProperty("armorLibraryId").GetString() ?? throw new ArgumentException("armorLibraryId required");
				bool visible = payload.Value.TryGetProperty("visible", out var value2) && value2.GetBoolean();
				return await _bridge.ArmorLibrarySetVisibilityAsync(armorLibraryId, visible);
			},
			["armorLibraryDelete"] = async (JsonElement? payload) =>
			{
				string armorLibraryId = payload?.GetProperty("armorLibraryId").GetString() ?? throw new ArgumentException("armorLibraryId required");
				return await _bridge.ArmorLibraryDeleteAsync(armorLibraryId);
			},
			["armorLibraryRenderVariants"] = async (JsonElement? payload) =>
			{
				string armorLibraryId = payload?.GetProperty("armorLibraryId").GetString() ?? throw new ArgumentException("armorLibraryId required");
				return await _bridge.ArmorLibraryRenderVariantsAsync(armorLibraryId);
			},
			["armorLibrarySetPreview"] = async (JsonElement? payload) =>
			{
				string armorLibraryId = payload?.GetProperty("armorLibraryId").GetString() ?? throw new ArgumentException("armorLibraryId required");
				string previewUrl = payload.Value.GetProperty("previewUrl").GetString() ?? throw new ArgumentException("previewUrl required");
				return await _bridge.ArmorLibrarySetPreviewAsync(armorLibraryId, previewUrl);
			},
			["reduxArmorRenderPreview"] = async (JsonElement? payload) =>
			{
				string reduxId = payload?.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				return await _bridge.ReduxArmorRenderPreviewAsync(reduxId);
			},
			["reduxArmorBackfillPreviews"] = async (JsonElement? _) =>
			{
				var (total, rendered) = await _bridge.ReduxArmorBackfillPreviewsAsync();
				return new { total, rendered };
			},
			["reduxArmorRenderVariants"] = async (JsonElement? payload) =>
			{
				string reduxId = payload?.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				return await _bridge.ReduxArmorRenderVariantsAsync(reduxId);
			},
			["reduxArmorVariantUrls"] = async (JsonElement? payload) =>
			{
				string reduxId = payload?.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				return await _bridge.ReduxArmorVariantUrlsAsync(reduxId);
			},
			["reduxArmorSetPreview"] = async (JsonElement? payload) =>
			{
				string reduxId = payload?.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				string previewUrl = payload.Value.GetProperty("previewUrl").GetString() ?? throw new ArgumentException("previewUrl required");
				return await _bridge.ReduxArmorSetPreviewAsync(reduxId, previewUrl);
			},
			["armorLibrarySetSupportedServers"] = async (JsonElement? payload) =>
			{
				string armorLibraryId = payload?.GetProperty("armorLibraryId").GetString() ?? throw new ArgumentException("armorLibraryId required");
				List<string> list = new List<string>();
				if (payload.Value.TryGetProperty("servers", out var value2) && value2.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item4 in value2.EnumerateArray())
					{
						if (item4.ValueKind == JsonValueKind.String)
						{
							string text = item4.GetString();
							if (!string.IsNullOrWhiteSpace(text))
							{
								list.Add(text);
							}
						}
					}
				}
				return await _bridge.ArmorLibrarySetSupportedServersAsync(armorLibraryId, list);
			},
			["armorLibraryInstall"] = async (JsonElement? payload) =>
			{
				string armorLibraryId = payload?.GetProperty("armorLibraryId").GetString() ?? throw new ArgumentException("armorLibraryId required");
				bool overlayMode = payload.Value.TryGetProperty("overlayMode", out var value2) && value2.GetBoolean();
				bool force = payload.Value.TryGetProperty("force", out var value3) && value3.GetBoolean();
				bool confirmWipe = payload.Value.TryGetProperty("confirmWipe", out var value4) && value4.GetBoolean();
				return await _bridge.ArmorLibraryInstallAsync(armorLibraryId, overlayMode, force, alreadyLocked: false, confirmWipe);
			},
			["importDlcRpfArmor"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				JsonElement value2 = payload.Value;
				DlcArmorImportRequestDto request = new DlcArmorImportRequestDto(value2.GetProperty("dlcRpfPath").GetString() ?? throw new ArgumentException("dlcRpfPath required"), value2.GetProperty("yddInternalPath").GetString() ?? throw new ArgumentException("yddInternalPath required"), value2.GetProperty("name").GetString() ?? throw new ArgumentException("name required"), value2.TryGetProperty("author", out var value3) ? value3.GetString() : null, value2.TryGetProperty("applyAutoFix", out var value4) && value4.GetBoolean(), value2.TryGetProperty("renameYtdFileName", out var value5) ? value5.GetString() : null, value2.TryGetProperty("renameOldTextureName", out var value6) ? value6.GetString() : null, value2.TryGetProperty("renameNewTextureName", out var value7) ? value7.GetString() : null, (value2.TryGetProperty("extraSources", out var value8) && value8.ValueKind == JsonValueKind.Array) ? value8.Deserialize<List<DlcArmorExtraSourceDto>>(JsonOptions) : null);
				return await _bridge.ImportDlcRpfArmorAsync(request);
			},
			["reduxApplyArmorSwap"] = async (JsonElement? payload) =>
			{
				string donorReduxId = payload?.GetProperty("donorReduxId").GetString() ?? throw new ArgumentException("donorReduxId required");
				Guid? donorVersionId = ParseOptionalGuid(payload, "donorVersionId");
				return await _bridge.ReduxApplyArmorSwapAsync(donorReduxId, donorVersionId);
			},
			["reduxClearArmor"] = async (JsonElement? _) => await _bridge.ReduxClearArmorAsync(),
			["getCurrentArmorInfo"] = async (JsonElement? _) => await _bridge.GetCurrentArmorInfoAsync(),
			["reduxUninstall"] = async (JsonElement? _) => await _bridge.ReduxUninstallAsync(),
			["reduxUninstallForceClean"] = async (JsonElement? _) => await _bridge.ReduxUninstallForceCleanAsync(),
			["reduxUninstallPreserve"] = async (JsonElement? _) => await _bridge.ReduxUninstallPreserveAsync(),
			["reduxCustomizeApply"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				JsonElement value2 = payload.Value;
				string reduxId = value2.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				CustomizationDraftDto draft = value2.GetProperty("draft").Deserialize<CustomizationDraftDto>(JsonOptions) ?? throw new ArgumentException("draft required");
				JsonElement value3;
				return (!value2.TryGetProperty("explicitStock", out value3) || value3.ValueKind != JsonValueKind.True) ? (await _bridge.ReduxCustomizeApplyAsync(reduxId, draft)) : (await _bridge.ReduxCustomizeApplyExplicitAsync(reduxId, draft));
			},
			["gtaVersionsList"] = async (JsonElement? _) => await _bridge.GtaVersionsListAsync(),
			["libraryList"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = default;
				string type = ((payload?.TryGetProperty("type", out value2) ?? false) ? value2.GetString() : null);
				return await _bridge.LibraryListAsync(type);
			},
			["gunpackWhitelistList"] = async (JsonElement? _) => await _bridge.GunpackWhitelistListAsync(),
			["gunpacksList"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = default;
				string search = ((payload?.TryGetProperty("search", out value2) ?? false) ? value2.GetString() : null);
				JsonElement value3 = default;
				string status = ((payload?.TryGetProperty("status", out value3) ?? false) ? value3.GetString() : null);
				return await _bridge.GunpacksListAsync(search, status);
			},
			["gunpackGet"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.GunpackGetAsync(id);
			},
			["gunpackGuns"] = async (JsonElement? payload) =>
			{
				string gunpackId = payload?.GetProperty("gunpackId").GetString() ?? throw new ArgumentException("gunpackId required");
				return await _bridge.GunpackGunsAsync(gunpackId);
			},
			["gunpackAllGuns"] = async (JsonElement? _) => await _bridge.GunpackAllGunsAsync(),
			["gunpackIncrementDownloads"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.GunpackIncrementDownloadsAsync(id);
			},
			["customGunsList"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = default;
				string search = ((payload?.TryGetProperty("search", out value2) ?? false) ? value2.GetString() : null);
				JsonElement value3 = default;
				string sort = ((payload?.TryGetProperty("sort", out value3) ?? false) ? value3.GetString() : null);
				JsonElement value4 = default;
				string viewerUserId = ((payload?.TryGetProperty("viewerUserId", out value4) ?? false) ? value4.GetString() : null);
				return await _bridge.CustomGunsListAsync(search, sort, viewerUserId);
			},
			["customGunsMine"] = async (JsonElement? payload) =>
			{
				string ownerUserId = payload?.GetProperty("ownerUserId").GetString() ?? throw new ArgumentException("ownerUserId required");
				return await _bridge.CustomGunsMineAsync(ownerUserId);
			},
			["customGunLimits"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = default;
				string text = ((payload?.TryGetProperty("ownerUserId", out value2) ?? false) ? value2.GetString() : null);
				return await _bridge.CustomGunLimitsAsync(text ?? string.Empty);
			},
			["customGunPatch"] = async (JsonElement? payload) =>
			{
				JsonElement jsonElement = payload ?? throw new ArgumentException("customGunPatch payload required");
				string id = jsonElement.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				CustomGunPatchDto patch = jsonElement.GetProperty("patch").Deserialize<CustomGunPatchDto>(JsonOptions) ?? throw new ArgumentException("patch required");
				await _bridge.CustomGunPatchAsync(id, patch);
				return (object?)null;
			},
			["customGunDelete"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				await _bridge.CustomGunDeleteAsync(id);
				return (object?)null;
			},
			["customGunInstall"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				await _bridge.CustomGunInstallAsync(id);
				return (object?)null;
			},
			["customSkinApplied"] = async (JsonElement? _) => await _bridge.CustomSkinAppliedAsync(),
			["customSkinRemove"] = async (JsonElement? payload) =>
			{
				string internalName = payload?.GetProperty("internalName").GetString() ?? throw new ArgumentException("internalName required");
				return await _bridge.CustomSkinRemoveAsync(internalName);
			},
			["workshopFlowLimits"] = async (JsonElement? _) => await _bridge.WorkshopFlowLimitsAsync(),
			["userGunpacksList"] = async (JsonElement? _) => await _bridge.UserGunpacksListAsync(),
			["userGunpackInstall"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				await _bridge.UserGunpackInstallAsync(id);
				return (object?)null;
			},
			["userGunpackDelete"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				await _bridge.UserGunpackDeleteAsync(id);
				return (object?)null;
			},
			["customGunPreviewDownload"] = async (JsonElement? payload) =>
			{
				string url = payload?.GetProperty("url").GetString() ?? throw new ArgumentException("url required");
				JsonElement value2 = default;
				string suggestedName = ((payload?.TryGetProperty("name", out value2) ?? false) ? (value2.GetString() ?? "gun_preview") : "gun_preview");
				return await _bridge.CustomGunPreviewDownloadAsync(url, suggestedName);
			},
			["workshopOpen"] = async (JsonElement? payload) =>
			{
				WorkshopOpenRequestDto req = (payload.HasValue ? payload.GetValueOrDefault().GetProperty("req").Deserialize<WorkshopOpenRequestDto>(JsonOptions) : null) ?? new WorkshopOpenRequestDto(null, null);
				return await _bridge.WorkshopOpenAsync(req);
			},
			["workshopReplaceTexture"] = async (JsonElement? payload) =>
			{
				JsonElement jsonElement = payload ?? throw new ArgumentException("workshopReplaceTexture payload required");
				string draftId = jsonElement.GetProperty("draftId").GetString() ?? throw new ArgumentException("draftId required");
				string textureName = jsonElement.GetProperty("textureName").GetString() ?? throw new ArgumentException("textureName required");
				string pngBase = jsonElement.GetProperty("pngBase64").GetString() ?? throw new ArgumentException("pngBase64 required");
				return await _bridge.WorkshopReplaceTextureAsync(draftId, textureName, pngBase);
			},
			["workshopSaveDraft"] = async (JsonElement? payload) =>
			{
				string draftId = payload?.GetProperty("draftId").GetString() ?? throw new ArgumentException("draftId required");
				await _bridge.WorkshopSaveDraftAsync(draftId);
				return (object?)null;
			},
			["workshopApplyToGame"] = async (JsonElement? payload) =>
			{
				string draftId = payload?.GetProperty("draftId").GetString() ?? throw new ArgumentException("draftId required");
				await _bridge.WorkshopApplyToGameAsync(draftId);
				return (object?)null;
			},
			["workshopPublish"] = async (JsonElement? payload) =>
			{
				JsonElement jsonElement = payload ?? throw new ArgumentException("workshopPublish payload required");
				string draftId = jsonElement.GetProperty("draftId").GetString() ?? throw new ArgumentException("draftId required");
				WorkshopPublishMetaDto meta = jsonElement.GetProperty("meta").Deserialize<WorkshopPublishMetaDto>(JsonOptions) ?? throw new ArgumentException("meta required");
				string ownerUserId = jsonElement.GetProperty("ownerUserId").GetString() ?? throw new ArgumentException("ownerUserId required");
				string ownerName = (jsonElement.TryGetProperty("ownerName", out var value2) ? (value2.GetString() ?? "player") : "player");
				return await _bridge.WorkshopPublishAsync(draftId, meta, ownerUserId, ownerName);
			},
			["gunpackVariantsList"] = async (JsonElement? payload) =>
			{
				string gunpackId = payload?.GetProperty("gunpackId").GetString() ?? throw new ArgumentException("gunpackId required");
				return await _bridge.GunpackVariantsListAsync(gunpackId);
			},
			["gunpackInstallAll"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("gunpackInstallAll payload required");
				}
				JsonElement value2 = payload.Value;
				string gunpackId = value2.GetProperty("gunpackId").GetString() ?? throw new ArgumentException("gunpackId required");
				Dictionary<string, string> dictionary = null;
				if (value2.TryGetProperty("perGunResolutions", out var value3) && value3.ValueKind == JsonValueKind.Object)
				{
					dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
					foreach (JsonProperty item5 in value3.EnumerateObject())
					{
						if (item5.Value.ValueKind == JsonValueKind.String)
						{
							dictionary[item5.Name] = item5.Value.GetString() ?? string.Empty;
						}
					}
				}
				Guid? variantId = null;
				if (value2.TryGetProperty("variantId", out var value4) && value4.ValueKind == JsonValueKind.String)
				{
					string text = value4.GetString();
					if (!string.IsNullOrEmpty(text) && Guid.TryParse(text, out var result))
					{
						variantId = result;
					}
				}
				return await _bridge.GunpackInstallAllAsync(gunpackId, dictionary, variantId);
			},
			["gunpackCheckInstallConflicts"] = async (JsonElement? payload) =>
			{
				string gunpackId = payload?.GetProperty("gunpackId").GetString() ?? throw new ArgumentException("gunpackId required");
				return await _bridge.GunpackCheckInstallConflictsAsync(gunpackId);
			},
			["gunpackInstallSelected"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("gunpackInstallSelected payload required");
				}
				JsonElement value2 = payload.Value;
				string gunpackId = value2.GetProperty("gunpackId").GetString() ?? throw new ArgumentException("gunpackId required");
				JsonElement property = value2.GetProperty("gunIds");
				List<Guid> list = new List<Guid>();
				foreach (JsonElement item6 in property.EnumerateArray())
				{
					if (Guid.TryParse(item6.GetString(), out var result))
					{
						list.Add(result);
					}
				}
				return await _bridge.GunpackInstallSelectedAsync(gunpackId, list);
			},
			["gunpackUninstall"] = async (JsonElement? _) => await _bridge.GunpackUninstallAsync(),
			["gunpackGetInstalledState"] = async (JsonElement? _) => await _bridge.GunpackGetInstalledStateAsync(),
			["gunpackUninstallLayer"] = async (JsonElement? payload) => await _bridge.GunpackUninstallLayerAsync(payload?.GetProperty("packId").GetString() ?? throw new ArgumentException("packId required")),
			["gunpackReleaseInfo"] = async (JsonElement? payload) =>
			{
				string gunpackId = payload?.GetProperty("gunpackId").GetString() ?? throw new ArgumentException("gunpackId required");
				return await _bridge.GunpackReleaseInfoAsync(gunpackId);
			},
			["gunpackVerifyInstalled"] = async (JsonElement? _) => await _bridge.GunpackVerifyInstalledAsync(),
			["reconcileInstallState"] = async (JsonElement? _) => await _bridge.ReconcileInstallStateAsync(),
			["selectedGunsList"] = async (JsonElement? _) => await _bridge.SelectedGunsListAsync(),
			["selectedGunsIsInstalled"] = async (JsonElement? payload) =>
			{
				string internalName = payload?.GetProperty("internalName").GetString() ?? throw new ArgumentException("internalName required");
				return await _bridge.SelectedGunsIsInstalledAsync(internalName);
			},
			["selectedGunsInstall"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("selectedGunsInstall payload required");
				}
				JsonElement value2 = payload.Value;
				string gunpackId = value2.GetProperty("gunpackId").GetString() ?? throw new ArgumentException("gunpackId required");
				string internalName = value2.GetProperty("internalName").GetString() ?? throw new ArgumentException("internalName required");
				return await _bridge.SelectedGunsInstallAsync(gunpackId, internalName);
			},
			["selectedGunsRemove"] = async (JsonElement? payload) =>
			{
				string internalName = payload?.GetProperty("internalName").GetString() ?? throw new ArgumentException("internalName required");
				return await _bridge.SelectedGunsRemoveAsync(internalName);
			},
			["selectedGunsRebuild"] = async (JsonElement? _) => await _bridge.SelectedGunsRebuildAsync(),
			["selectedGunsUninstallAll"] = async (JsonElement? _) => await _bridge.SelectedGunsUninstallAllAsync(),
			["selectedGunsVerify"] = async (JsonElement? _) => await _bridge.SelectedGunsVerifyAsync(),
			["gunAttachmentsGet"] = (JsonElement? _) => Task.FromResult((object)_bridge.GunAttachmentsGet()),
			["gunAttachmentsSet"] = async (JsonElement? payload) => await _bridge.GunAttachmentsSetAsync(!payload.HasValue || !payload.Value.TryGetProperty("invisible", out var value2) || value2.GetBoolean()),
			["gunScaleGet"] = (JsonElement? _) => Task.FromResult((object)_bridge.GunScaleGet()),
			["gunScaleSet"] = async (JsonElement? payload) =>
			{
				string text = Opt(payload, "internalName");
				float? scale = ((payload.HasValue && payload.Value.TryGetProperty("scale", out var value2) && value2.ValueKind == JsonValueKind.Number) ? new float?(value2.GetSingle()) : ((float?)null));
				return await _bridge.GunScaleSetAsync(string.IsNullOrWhiteSpace(text) ? null : text, scale);
			},
			["gunpackAttachmentsCatalog"] = async (JsonElement? _) => await _bridge.GunpackAttachmentsCatalogAsync(),
			["gunpackAttachmentsLook"] = async (JsonElement? payload) => await _bridge.GunpackAttachmentsLookAsync(Opt(payload, "packId") ?? throw new ArgumentException("packId required")),
			["userGunpackSetAttachments"] = async (JsonElement? payload) => await _bridge.UserGunpackSetAttachmentsAsync(Opt(payload, "id") ?? throw new ArgumentException("id required"), payload.HasValue && payload.GetValueOrDefault().TryGetProperty("hide", out var value2) && value2.ValueKind == JsonValueKind.True),
			["weaponDefaultsGet"] = async (JsonElement? payload) => await _bridge.WeaponDefaultsGetAsync(Opt(payload, "internalName") ?? throw new ArgumentException("internalName required")),
			["weaponDefaultsSet"] = async (JsonElement? payload) => await _bridge.WeaponDefaultsSetAsync(Opt(payload, "internalName") ?? throw new ArgumentException("internalName required"), Opt(payload, "bone") ?? throw new ArgumentException("bone required"), Opt(payload, "component"), payload.HasValue && payload.GetValueOrDefault().TryGetProperty("reset", out var value2) && value2.ValueKind == JsonValueKind.True),
			["ambientMixStatus"] = async (JsonElement? _) => await _bridge.AmbientMixStatusAsync(),
			["ambientMixApply"] = async (JsonElement? payload) =>
			{
				Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
				if (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("levels", out var value2) && value2.ValueKind == JsonValueKind.Object)
				{
					foreach (JsonProperty item7 in value2.EnumerateObject())
					{
						if (item7.Value.ValueKind == JsonValueKind.Number && item7.Value.TryGetInt32(out var value3))
						{
							dictionary[item7.Name] = value3;
						}
					}
				}
				return await _bridge.AmbientMixApplyAsync(dictionary);
			},
			["ambientMixRemove"] = async (JsonElement? _) => await _bridge.AmbientMixRemoveAsync(),
			["skyEditorStatus"] = async (JsonElement? _) => await _bridge.SkyEditorStatusAsync(),
			["skyEditorBasePack"] = async (JsonElement? _) => await _bridge.SkyEditorBasePackAsync(),
			["skyEditorApply"] = async (JsonElement? payload) => await _bridge.SkyEditorApplyAsync(Opt(payload, "settings") ?? "{}"),
			["skyEditorReset"] = async (JsonElement? _) => await _bridge.SkyEditorResetAsync(),
			["ambientMixPreview"] = async (JsonElement? payload) => await _bridge.AmbientMixPreviewAsync(Opt(payload, "channel") ?? throw new ArgumentException("channel required"), (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("index", out var value2) && value2.ValueKind == JsonValueKind.Number && value2.TryGetInt32(out var value3)) ? value3 : 0),
			["ambientReplaceList"] = async (JsonElement? payload) => await _bridge.AmbientReplaceListAsync(Opt(payload, "channel") ?? throw new ArgumentException("channel required")),
			["ambientReplacePreview"] = async (JsonElement? payload) => await _bridge.AmbientReplacePreviewAsync(Opt(payload, "key") ?? throw new ArgumentException("key required"), payload.HasValue && payload.GetValueOrDefault().TryGetProperty("mine", out var value2) && value2.ValueKind == JsonValueKind.True),
			["ambientReplaceSet"] = async (JsonElement? payload) => await _bridge.AmbientReplaceSetAsync(Opt(payload, "channel") ?? throw new ArgumentException("channel required"), Opt(payload, "key") ?? throw new ArgumentException("key required"), Opt(payload, "name") ?? "sound.wav", Opt(payload, "wav") ?? throw new ArgumentException("wav required")),
			["ambientReplaceClear"] = async (JsonElement? payload) => await _bridge.AmbientReplaceClearAsync(Opt(payload, "key") ?? throw new ArgumentException("key required")),
			["ambientReplaceApply"] = async (JsonElement? _) => await _bridge.AmbientReplaceApplyAsync(),
			["installMod"] = value,
			["uninstallMod"] = value,
			["compareRpf"] = value,
			["getDownloadQueue"] = value,
			["applyColorization"] = value,
			["extractComponent"] = value,
			["rollback"] = value,
			["verifyRpf"] = value,
			["applySettingsXml"] = value,
			["hntCodeExport"] = async (JsonElement? payload) =>
			{
				string userId = payload?.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				bool includeRedux = TryFlag("includeRedux");
				bool includeGunpack = TryFlag("includeGunpack");
				bool includeSelectedGuns = TryFlag("includeSelectedGuns");
				bool includeComponents = TryFlag("includeComponents");
				List<string> list = null;
				if (payload.Value.TryGetProperty("gunFilter", out var value2) && value2.ValueKind == JsonValueKind.Array)
				{
					list = (from x in value2.EnumerateArray()
						where x.ValueKind == JsonValueKind.String
						select x.GetString() into x
						where !string.IsNullOrWhiteSpace(x)
						select x).ToList();
					if (list.Count == 0)
					{
						list = null;
					}
				}
				return await _bridge.HntCodeExportAsync(userId, includeRedux, includeGunpack, includeSelectedGuns, includeComponents, list);
				bool TryFlag(string name)
				{
					if (!payload.HasValue || !payload.Value.TryGetProperty(name, out var value3))
					{
						return true;
					}
					return value3.ValueKind != JsonValueKind.False;
				}
			},
			["hntCodePreview"] = async (JsonElement? payload) =>
			{
				string code = payload?.GetProperty("code").GetString() ?? throw new ArgumentException("code required");
				return await _bridge.HntCodePreviewAsync(code);
			},
			["hntCodeApply"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				HntPayloadDto payload2 = payload.Value.GetProperty("payload").Deserialize<HntPayloadDto>(JsonOptions) ?? throw new ArgumentException("payload required");
				return await _bridge.HntCodeApplyAsync(payload2);
			},
			["hntCodeDraft"] = async (JsonElement? _) => await _bridge.HntCodeDraftAsync(),
			["hntCodeListMy"] = async (JsonElement? payload) =>
			{
				string userId = payload?.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				return await _bridge.HntCodeListMyAsync(userId);
			},
			["hntCodeDelete"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				JsonElement value2 = payload.Value;
				string code = value2.GetProperty("code").GetString() ?? throw new ArgumentException("code required");
				string userId = value2.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				return await _bridge.HntCodeDeleteAsync(code, userId);
			},
			["userBuildsList"] = async (JsonElement? payload) =>
			{
				string search = null;
				string authorUserId = null;
				if (payload.HasValue)
				{
					if (payload.Value.TryGetProperty("search", out var value2) && value2.ValueKind != JsonValueKind.Null)
					{
						search = value2.GetString();
					}
					if (payload.Value.TryGetProperty("authorUserId", out var value3) && value3.ValueKind != JsonValueKind.Null)
					{
						authorUserId = value3.GetString();
					}
				}
				return await _bridge.UserBuildsListAsync(search, authorUserId);
			},
			["userBuildGet"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.UserBuildGetAsync(id);
			},
			["userBuildGetByHntCode"] = async (JsonElement? payload) =>
			{
				string hntCode = payload?.GetProperty("hntCode").GetString() ?? throw new ArgumentException("hntCode required");
				return await _bridge.UserBuildGetByHntCodeAsync(hntCode);
			},
			["userBuildCreate"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				UserBuildDto dto = payload.Value.Deserialize<UserBuildDto>(JsonOptions) ?? throw new ArgumentException("could not parse build dto");
				return await _bridge.UserBuildCreateAsync(dto);
			},
			["userBuildDelete"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				await _bridge.UserBuildDeleteAsync(id);
				return (object?)null;
			},
			["userBuildIncrementDownloads"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.UserBuildIncrementDownloadsAsync(id);
			},
			["userBuildIncrementViews"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.UserBuildIncrementViewsAsync(id);
			},
			["donorPickCounts"] = async (JsonElement? payload) =>
			{
				string component = payload?.GetProperty("component").GetString() ?? throw new ArgumentException("component required");
				return await _bridge.DonorPickCountsAsync(component);
			},
			["donorPickIncrement"] = async (JsonElement? payload) =>
			{
				string donorReduxId = payload?.GetProperty("donorReduxId").GetString() ?? throw new ArgumentException("donorReduxId required");
				string component = payload?.GetProperty("component").GetString() ?? throw new ArgumentException("component required");
				return await _bridge.DonorPickIncrementAsync(donorReduxId, component);
			},
			["userBuildSubmit"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				UserBuildDto dto = payload.Value.Deserialize<UserBuildDto>(JsonOptions) ?? throw new ArgumentException("could not parse build dto");
				return await _bridge.UserBuildSubmitAsync(dto);
			},
			["userBuildUpdate"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string id = payload.Value.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				JsonElement property = payload.Value.GetProperty("patch");
				Dictionary<string, object> dictionary = new Dictionary<string, object>();
				foreach (JsonProperty item8 in property.EnumerateObject())
				{
					dictionary[item8.Name] = JsonElementToObject(item8.Value);
				}
				return await _bridge.UserBuildUpdateAsync(id, dictionary);
			},
			["userBuildUploadSettingsXml"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string buildId = payload.Value.GetProperty("buildId").GetString() ?? throw new ArgumentException("buildId required");
				string sourceXmlPath = payload.Value.GetProperty("sourceXmlPath").GetString() ?? throw new ArgumentException("sourceXmlPath required");
				return await _bridge.UserBuildUploadSettingsXmlAsync(buildId, sourceXmlPath);
			},
			["userBuildUploadCover"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string sourcePath = payload.Value.GetProperty("sourcePath").GetString() ?? throw new ArgumentException("sourcePath required");
				return await _bridge.UserBuildUploadCoverAsync(sourcePath);
			},
			["getCurrentMinimapInfo"] = async (JsonElement? _) => await _bridge.GetCurrentMinimapInfoAsync(),
			["getInstalledDraft"] = async (JsonElement? _) => await _bridge.GetInstalledDraftAsync(),
			["getCurrentReduxId"] = async (JsonElement? _) => await _bridge.GetCurrentReduxIdAsync(),
			["getCurrentReduxVersionId"] = async (JsonElement? _) => await _bridge.GetCurrentReduxVersionIdAsync(),
			["reduxApplyMinimap"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string source = payload.Value.GetProperty("source").GetString() ?? throw new ArgumentException("source required");
				string id = payload.Value.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				string displayName = null;
				if (payload.Value.TryGetProperty("displayName", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					displayName = value2.GetString();
				}
				return await _bridge.ReduxApplyMinimapAsync(source, id, displayName);
			},
			["timecycleInstall"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string donorReduxId = payload.Value.GetProperty("donorReduxId").GetString() ?? throw new ArgumentException("donorReduxId required");
				string displayName = null;
				if (payload.Value.TryGetProperty("displayName", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					displayName = value2.GetString();
				}
				string donorVersionId = null;
				if (payload.Value.TryGetProperty("donorVersionId", out var value3) && value3.ValueKind == JsonValueKind.String)
				{
					donorVersionId = value3.GetString();
				}
				return await _bridge.TimecycleInstallAsync(donorReduxId, displayName, donorVersionId);
			},
			["getCurrentTimecycleInfo"] = async (JsonElement? _) => await _bridge.GetCurrentTimecycleInfoAsync(),
			["timecycleRestoreVanilla"] = async (JsonElement? _) => await _bridge.TimecycleRestoreVanillaAsync(),
			["fxInstall"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string kind = payload.Value.GetProperty("kind").GetString() ?? throw new ArgumentException("kind required");
				string donorReduxId = payload.Value.GetProperty("donorReduxId").GetString() ?? throw new ArgumentException("donorReduxId required");
				string displayName = ((payload.Value.TryGetProperty("displayName", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				string donorVersionId = ((payload.Value.TryGetProperty("donorVersionId", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				bool tracersOnly = payload.Value.TryGetProperty("tracersOnly", out var value4) && value4.ValueKind == JsonValueKind.True;
				bool showOwnTracers = payload.Value.TryGetProperty("showOwnTracers", out var value5) && value5.ValueKind == JsonValueKind.True;
				return await _bridge.FxInstallAsync(kind, donorReduxId, displayName, donorVersionId, tracersOnly, showOwnTracers);
			},
			["getCurrentFxInfo"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				return await _bridge.GetCurrentFxInfoAsync(payload.Value.GetProperty("kind").GetString() ?? "");
			},
			["fxMixInstall"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				List<FxMixPickDto> list = new List<FxMixPickDto>();
				foreach (JsonElement item9 in payload.Value.GetProperty("picks").EnumerateArray())
				{
					JsonElement el = item9;
					string text = Str("target");
					string text2 = Str("donorReduxId");
					if (!string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(text2))
					{
						list.Add(new FxMixPickDto(text, text2, Str("donorVersionId"), Str("displayName")));
					}
					string? Str(string n)
					{
						if (!el.TryGetProperty(n, out var value2) || value2.ValueKind != JsonValueKind.String)
						{
							return null;
						}
						return value2.GetString();
					}
				}
				return await _bridge.FxMixInstallAsync(list.ToArray());
			},
			["getFxMixPicks"] = async (JsonElement? _) => await _bridge.GetFxMixPicksAsync(),
			["fxRestore"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				return await _bridge.FxRestoreAsync(payload.Value.GetProperty("kind").GetString() ?? "");
			},
			["treesInstall"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string treeId = payload.Value.GetProperty("treeId").GetString() ?? throw new ArgumentException("treeId required");
				string displayName = null;
				if (payload.Value.TryGetProperty("displayName", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					displayName = value2.GetString();
				}
				return await _bridge.TreesInstallAsync(treeId, displayName);
			},
			["getCurrentTreesInfo"] = async (JsonElement? _) => await _bridge.GetCurrentTreesInfoAsync(),
			["treesRestore"] = async (JsonElement? _) => await _bridge.TreesRestoreAsync(),
			["roadsInstall"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string roadId = payload.Value.GetProperty("roadId").GetString() ?? throw new ArgumentException("roadId required");
				string displayName = null;
				if (payload.Value.TryGetProperty("displayName", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					displayName = value2.GetString();
				}
				return await _bridge.RoadsInstallAsync(roadId, displayName);
			},
			["getCurrentRoadsInfo"] = async (JsonElement? _) => await _bridge.GetCurrentRoadsInfoAsync(),
			["roadsRestore"] = async (JsonElement? _) => await _bridge.RoadsRestoreAsync(),
			["getRoadsFixStatus"] = async (JsonElement? _) => await _bridge.GetRoadsFixStatusAsync(),
			["roadsFixApply"] = async (JsonElement? _) => await _bridge.RoadsFixApplyAsync(),
			["customRoadsStatus"] = async (JsonElement? _) => await _bridge.CustomRoadsStatusAsync(),
			["customRoadsInventory"] = async (JsonElement? payload) =>
			{
				string text = null;
				if (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("baseId", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					text = value2.GetString();
				}
				return await _bridge.CustomRoadsInventoryAsync(text ?? "game");
			},
			["customRoadsPlace"] = async (JsonElement? payload) =>
			{
				string text = null;
				string text2 = null;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.TryGetProperty("baseId", out var value2) && value2.ValueKind == JsonValueKind.String)
					{
						text = value2.GetString();
					}
					if (valueOrDefault.TryGetProperty("placeId", out var value3) && value3.ValueKind == JsonValueKind.String)
					{
						text2 = value3.GetString();
					}
				}
				return await _bridge.CustomRoadsPlaceAsync(text ?? "game", text2 ?? "");
			},
			["customRoadsPlacesWarm"] = async (JsonElement? payload) =>
			{
				string text = null;
				if (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("baseId", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					text = value2.GetString();
				}
				return await _bridge.CustomRoadsPlacesWarmAsync(text ?? "game");
			},
			["customRoadsPreviewSheets"] = async (JsonElement? payload) =>
			{
				string text = null;
				int maxSize = 512;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.TryGetProperty("baseId", out var value2) && value2.ValueKind == JsonValueKind.String)
					{
						text = value2.GetString();
					}
					if (valueOrDefault.TryGetProperty("maxSize", out var value3) && value3.ValueKind == JsonValueKind.Number)
					{
						maxSize = value3.GetInt32();
					}
				}
				return await _bridge.CustomRoadsPreviewSheetsAsync(text ?? "game", maxSize);
			},
			["customRoadsStoreImage"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string dataUrl = payload.Value.GetProperty("dataUrl").GetString() ?? throw new ArgumentException("dataUrl required");
				return await _bridge.CustomRoadsStoreImageAsync(dataUrl);
			},
			["customRoadsInstall"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string lookJson = payload.Value.GetProperty("lookJson").GetString() ?? throw new ArgumentException("lookJson required");
				string name = null;
				string workId = null;
				if (payload.Value.TryGetProperty("name", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					name = value2.GetString();
				}
				if (payload.Value.TryGetProperty("workId", out var value3) && value3.ValueKind == JsonValueKind.String)
				{
					workId = value3.GetString();
				}
				return await _bridge.CustomRoadsInstallAsync(lookJson, name, workId);
			},
			["customRoadsCancel"] = async (JsonElement? _) => await _bridge.CustomRoadsCancelAsync(),
			["customRoadsRestore"] = async (JsonElement? _) => await _bridge.CustomRoadsRestoreAsync(),
			["getCurrentCustomRoadsInfo"] = async (JsonElement? _) => await _bridge.GetCurrentCustomRoadsInfoAsync(),
			["customRoadsGetImage"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				return await _bridge.CustomRoadsGetImageAsync(payload.Value.GetProperty("id").GetString() ?? "");
			},
			["customRoadsWorksList"] = async (JsonElement? _) => await _bridge.CustomRoadsWorksListAsync(),
			["customRoadsWorkSave"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				JsonElement value2 = payload.Value;
				string id = ((value2.TryGetProperty("id", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				string thumb = ((value2.TryGetProperty("thumb", out var value4) && value4.ValueKind == JsonValueKind.String) ? value4.GetString() : null);
				string name = value2.GetProperty("name").GetString() ?? "";
				string lookJson = value2.GetProperty("lookJson").GetString() ?? throw new ArgumentException("lookJson required");
				return await _bridge.CustomRoadsWorkSaveAsync(id, name, lookJson, thumb);
			},
			["customRoadsWorkDelete"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				return await _bridge.CustomRoadsWorkDeleteAsync(payload.Value.GetProperty("id").GetString() ?? "");
			},
			["customRoadsWorkShare"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string userId = payload.Value.GetProperty("userId").GetString() ?? "";
				return await _bridge.CustomRoadsWorkShareAsync(userId, payload.Value.GetProperty("id").GetString() ?? "");
			},
			["customRoadsWorkImport"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				return await _bridge.CustomRoadsWorkImportAsync(payload.Value.GetProperty("code").GetString() ?? "");
			},
			["graphicsModRestore"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string modId = payload.Value.GetProperty("modId").GetString() ?? throw new ArgumentException("modId required");
				return await _bridge.GraphicsModRestoreAsync(modId);
			},
			["getInstalledGraphicsMods"] = async (JsonElement? _) => await _bridge.GetInstalledGraphicsModsAsync(),
			["minimapSetRangeRings"] = async (JsonElement? payload) =>
			{
				List<int> list = new List<int>();
				if (payload.HasValue && payload.Value.TryGetProperty("radiiMeters", out var value2) && value2.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item10 in value2.EnumerateArray())
					{
						if (item10.TryGetInt32(out var value3))
						{
							list.Add(value3);
						}
					}
				}
				return await _bridge.MinimapSetRangeRingsAsync(list.ToArray());
			},
			["minimapGetRangeRings"] = async (JsonElement? _) => await _bridge.MinimapGetRangeRingsAsync(),
			["minimapLayoutGet"] = async (JsonElement? _) => await _bridge.MinimapLayoutGetAsync(),
			["minimapLayoutApply"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string ratio = payload.Value.GetProperty("ratio").GetString() ?? throw new ArgumentException("ratio required");
				string placement = payload.Value.GetProperty("placement").GetString() ?? throw new ArgumentException("placement required");
				bool transparent = payload.Value.TryGetProperty("transparent", out var value2) && value2.ValueKind == JsonValueKind.True;
				return await _bridge.MinimapLayoutApplyAsync(ratio, placement, transparent, MinimapScaleArg(payload.Value, "scaleX"), MinimapScaleArg(payload.Value, "scaleY"));
			},
			["minimapLayoutApplyCustom"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string ratio = ((payload.Value.TryGetProperty("ratio", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "16:9") : "16:9");
				double posX = payload.Value.GetProperty("posX").GetDouble();
				double posY = payload.Value.GetProperty("posY").GetDouble();
				bool transparent = payload.Value.TryGetProperty("transparent", out var value3) && value3.ValueKind == JsonValueKind.True;
				return await _bridge.MinimapLayoutApplyCustomAsync(ratio, posX, posY, transparent, MinimapScaleArg(payload.Value, "scaleX"), MinimapScaleArg(payload.Value, "scaleY"));
			},
			["minimapLayoutGetPresets"] = async (JsonElement? _) => await _bridge.MinimapLayoutPresetsAsync(),
			["minimapGetSafezone"] = async (JsonElement? _) => await _bridge.MinimapGetSafezoneAsync(),
			["minimapGetScreen"] = async (JsonElement? _) => await _bridge.MinimapGetScreenAsync(),
			["fileToDataUrl"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string path = payload.Value.GetProperty("path").GetString() ?? throw new ArgumentException("path required");
				return await _bridge.FileToDataUrlAsync(path);
			},
			["minimapGetTweaks"] = async (JsonElement? _) => await _bridge.MinimapGetTweaksAsync(),
			["minimapGetSave"] = async (JsonElement? _) => await _bridge.MinimapGetSaveAsync(),
			["minimapWriteSave"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string name = ((payload.Value.TryGetProperty("name", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "") : "");
				MinimapTweaksDto tweaks = JsonSerializer.Deserialize<MinimapTweaksDto>(payload.Value.GetProperty("tweaks").GetRawText(), new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? throw new ArgumentException("tweaks required");
				return await _bridge.MinimapWriteSaveAsync(name, tweaks);
			},
			["minimapClearSave"] = async (JsonElement? _) =>
			{
				await _bridge.MinimapClearSaveAsync();
				return (object?)null;
			},
			["minimapWorksList"] = async (JsonElement? _) => await _bridge.MinimapWorksListAsync(),
			["minimapWorkSave"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string id = ((payload.Value.TryGetProperty("id", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				string name = ((payload.Value.TryGetProperty("name", out var value3) && value3.ValueKind == JsonValueKind.String) ? (value3.GetString() ?? "") : "");
				MinimapTweaksDto tweaks = JsonSerializer.Deserialize<MinimapTweaksDto>(payload.Value.GetProperty("tweaks").GetRawText(), new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? throw new ArgumentException("tweaks required");
				MinimapWorkBaseDto setBase = null;
				if (payload.Value.TryGetProperty("base", out var bv))
				{
					setBase = new MinimapWorkBaseDto(S("kind"), S("id"), S("name"));
				}
				return await _bridge.MinimapWorkSaveAsync(id, name, tweaks, setBase);
				string? S(string p)
				{
					if (bv.ValueKind != JsonValueKind.Object || !bv.TryGetProperty(p, out var value4) || value4.ValueKind != JsonValueKind.String)
					{
						return null;
					}
					return value4.GetString();
				}
			},
			["fxWorkshopState"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxWorkshopStateAsync(OptionalBool(p, "light") == true)),
			["fxWorkshopWeapons"] = (JsonElement? _) => Fx(async (IFxWorkshopBridge fx) => await fx.FxWorkshopWeaponsAsync()),
			["fxWorkshopLivePack"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxWorkshopLivePackAsync((!p.HasValue || !p.GetValueOrDefault().TryGetProperty("quality", out var value2) || value2.ValueKind != JsonValueKind.Number) ? 1 : value2.GetInt32())),
			["fxWorkshopPlan"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxWorkshopPlanAsync(Opt(p, "doc") ?? "")),
			["fxWorkshopApply"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxWorkshopApplyAsync(Opt(p, "doc") ?? "")),
			["fxWorkshopRemove"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxWorkshopRemoveAsync((p.HasValue && p.GetValueOrDefault().TryGetProperty("parts", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (from e in value2.EnumerateArray()
				where e.ValueKind == JsonValueKind.String
				select e.GetString() ?? "").ToList() : new List<string>())),
			["fxWorkshopHeal"] = (JsonElement? _) => Fx(async (IFxWorkshopBridge fx) => await fx.FxWorkshopHealAsync()),
			["fxWorksList"] = (JsonElement? _) => Fx(async (IFxWorkshopBridge fx) => await fx.FxWorksListAsync()),
			["fxWorkLoad"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxWorkLoadAsync(Opt(p, "id") ?? "")),
			["fxWorkSave"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxWorkSaveAsync(Opt(p, "id") ?? "", Opt(p, "doc") ?? "")),
			["fxWorkDelete"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) =>
			{
				await fx.FxWorkDeleteAsync(Opt(p, "id") ?? "");
				return (object?)null;
			}),
			["fxFirePack"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxFirePackAsync(OptInt(p, "quality") ?? 1, Opt(p, "donorReduxId"), Opt(p, "donorVersionId"))),
			["fxMuzzlePack"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxMuzzlePackAsync(OptInt(p, "quality") ?? 1)),
			["fireWorkPublish"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FireWorkPublishAsync(Opt(p, "doc") ?? "", Opt(p, "name") ?? "")),
			["fireWorkUnpublish"] = (JsonElement? _) => Fx(async (IFxWorkshopBridge fx) => await fx.FireWorkUnpublishAsync()),
			["firePlayersList"] = (JsonElement? _) => Fx(async (IFxWorkshopBridge fx) => await fx.FirePlayersListAsync()),
			["firePlayerTaken"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FirePlayerTakenAsync(Opt(p, "id") ?? "")),
			["armorEdState"] = (JsonElement? _) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorEdStateAsync()),
			["armorEdBody"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorEdBodyAsync(Opt(p, "gender") ?? "", Opt(p, "outfit"))),
			["armorEdOpen"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorEdOpenAsync(Opt(p, "kind") ?? "", Opt(p, "id"), Opt(p, "path"))),
			["armorEdPickFile"] = (JsonElement? _) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorEdPickFileAsync()),
			["armorEdOutfit"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorEdOutfitAsync(Opt(p, "gender") ?? "", Opt(p, "kind") ?? "", OptInt(p, "id") ?? throw new ArgumentException("id required"), Opt(p, "folder") ?? "", Opt(p, "ydd") ?? "", Opt(p, "ytd") ?? "", OptInt(p, "with"))),
			["armorWorksList"] = (JsonElement? _) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorksListAsync()),
			["armorWorkCreate"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkCreateAsync(Opt(p, "sourceKey") ?? throw new ArgumentException("sourceKey required"), Opt(p, "name"))),
			["armorWorkGet"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkGetAsync(Opt(p, "id") ?? throw new ArgumentException("id required"))),
			["armorWorkUpdate"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkUpdateAsync(Opt(p, "id") ?? throw new ArgumentException("id required"), ArmorWorkPatchFrom(p))),
			["armorWorkSetTexture"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkSetTextureAsync(Opt(p, "id") ?? throw new ArgumentException("id required"), Opt(p, "gender") ?? throw new ArgumentException("gender required"), OptInt(p, "index") ?? throw new ArgumentException("index required"), Opt(p, "png") ?? throw new ArgumentException("png required"), ArmorEditPayloadFrom(p))),
			["armorWorkResetTexture"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkResetTextureAsync(Opt(p, "id") ?? throw new ArgumentException("id required"), Opt(p, "gender") ?? throw new ArgumentException("gender required"), OptInt(p, "index"))),
			["armorWorkSetCover"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkSetCoverAsync(Opt(p, "id") ?? throw new ArgumentException("id required"), Opt(p, "webp") ?? throw new ArgumentException("webp required"))),
			["armorWorkDuplicate"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkDuplicateAsync(Opt(p, "id") ?? throw new ArgumentException("id required"))),
			["armorWorkDelete"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkDeleteAsync(Opt(p, "id") ?? throw new ArgumentException("id required"))),
			["armorWorkInstall"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkInstallAsync(Opt(p, "id") ?? throw new ArgumentException("id required"), OptionalBool(p, "confirmWipe") == true)),
			["armorWorkPublish"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkPublishAsync(Opt(p, "id") ?? throw new ArgumentException("id required"))),
			["armorTypesState"] = (JsonElement? _) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorTypesStateAsync()),
			["armorTypeInstall"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorTypeInstallAsync(Opt(p, "workId") ?? throw new ArgumentException("workId required"), Opt(p, "type") ?? throw new ArgumentException("type required"), OptionalBool(p, "confirmWipe") == true)),
			["armorTypeRollback"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorTypeRollbackAsync(Opt(p, "type") ?? throw new ArgumentException("type required"))),
			["armorCommunityList"] = (JsonElement? _) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorCommunityListAsync()),
			["armorCommunityTake"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorCommunityTakeAsync(Opt(p, "id") ?? throw new ArgumentException("id required"))),
			["armorCommunityInstall"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorCommunityInstallAsync(Opt(p, "id") ?? throw new ArgumentException("id required"), OptionalBool(p, "confirmWipe") == true)),
			["armorCommunityRemove"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorCommunityRemoveAsync(Opt(p, "id") ?? throw new ArgumentException("id required"))),
			["armorWorkCharmImage"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkCharmImageAsync(Opt(p, "id") ?? throw new ArgumentException("id required"), Opt(p, "png") ?? throw new ArgumentException("png required"))),
			["armorWorkSetCharms"] = (JsonElement? p) => Armor(async (IArmorEditorBridge ab) => await ab.ArmorWorkSetCharmsAsync(Opt(p, "id") ?? throw new ArgumentException("id required"), Opt(p, "gender") ?? throw new ArgumentException("gender required"), AppBridge.ArmorCharmsFromJson((p.HasValue && p.GetValueOrDefault().TryGetProperty("charms", out var value2) && value2.ValueKind == JsonValueKind.Array) ? value2.GetRawText() : null))),
			["fxKillSignImport"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxKillSignImportAsync(Opt(p, "dataUrl") ?? "")),
			["fxKillSignGet"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxKillSignGetAsync(Opt(p, "id") ?? "")),
			["fxKillDonor"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxKillDonorAsync(Opt(p, "reduxId") ?? "", Opt(p, "versionId"))),
			["fxKillImport"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxKillImportAsync(Opt(p, "source") ?? "files", AppBridge.KillImportFiles(p))),
			["fxHitsDonor"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxHitsDonorAsync(Opt(p, "reduxId") ?? "", Opt(p, "versionId"))),
			["fxHitsTexture"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxHitsTextureAsync(Opt(p, "shape") ?? "game", (p.HasValue && p.GetValueOrDefault().TryGetProperty("count", out var value2) && value2.ValueKind == JsonValueKind.Number) ? value2.GetInt32() : 4, Opt(p, "texture"))),
			["fxHitsPicture"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.FxHitsPictureAsync(Opt(p, "dataUrl") ?? "")),
			["fxKillSignSheetImport"] = (JsonElement? p) =>
			{
				return Fx(async (IFxWorkshopBridge fx) =>
				{
					List<int> timeline = ((p.HasValue && p.GetValueOrDefault().TryGetProperty("timeline", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (from e in value2.EnumerateArray()
						where e.ValueKind == JsonValueKind.Number
						select e.GetInt32()).ToList() : new List<int>());
					return await fx.FxKillSignSheetImportAsync(Opt(p, "dataUrl") ?? "", Int("cellW"), Int("cellH"), Int("cols"), timeline, Int("fps"));
				});
				int Int(string name)
				{
					if (!p.HasValue || !p.GetValueOrDefault().TryGetProperty(name, out var value2) || value2.ValueKind != JsonValueKind.Number)
					{
						return 0;
					}
					return value2.GetInt32();
				}
			},
			["reticleAmmoState"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.ReticleAmmoStateAsync(OptionalBool(p, "light") == true)),
			["reticleAmmoApply"] = (JsonElement? p) => Fx(async (IFxWorkshopBridge fx) => await fx.ReticleAmmoApplyAsync(Opt(p, "part"))),
			["hudTargetHpState"] = (JsonElement? _) => Hud(async (IHudElementsBridge h) => await h.HudTargetHpStateAsync()),
			["hudTargetHpApply"] = (JsonElement? p) => Hud(async (IHudElementsBridge h) => await h.HudTargetHpApplyAsync(Opt(p, "part"))),
			["hudKillMarkState"] = (JsonElement? _) => Hud(async (IHudElementsBridge h) => await h.HudKillMarkStateAsync()),
			["hudKillMarkApply"] = (JsonElement? p) => Hud(async (IHudElementsBridge h) => await h.HudKillMarkApplyAsync(Opt(p, "design"), Opt(p, "png"))),
			["arenaState"] = async (JsonElement? p) => await _bridge.ArenaStateAsync(Opt(p, "place")),
			["arenaPrepareBase"] = async (JsonElement? p) => await _bridge.ArenaPrepareBaseAsync(Opt(p, "place"), Opt(p, "ticket")),
			["arenaCancelPrepare"] = (JsonElement? p) =>
			{
				_bridge.ArenaCancelPrepare(Opt(p, "ticket") ?? "");
				return Task.FromResult<object>(null);
			},
			["arenaStoreImage"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				return await _bridge.ArenaStoreImageAsync(payload.Value.GetProperty("dataUrl").GetString() ?? "");
			},
			["arenaStoreAtlasPart"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				JsonElement value2 = payload.Value;
				return await _bridge.ArenaStoreAtlasPartAsync(value2.GetProperty("token").GetString() ?? "", value2.GetProperty("index").GetInt32(), value2.GetProperty("count").GetInt32(), value2.GetProperty("dataUrl").GetString() ?? "");
			},
			["arenaSaveDraft"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				await _bridge.ArenaSaveDraftAsync(payload.Value.GetProperty("recipe").GetString() ?? "", Opt(payload, "place"));
				return (object?)null;
			},
			["arenaApply"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				return await _bridge.ArenaApplyAsync(payload.Value.GetProperty("recipe").GetString() ?? "", Opt(payload, "place"));
			},
			["arenaRemove"] = async (JsonElement? p) => await _bridge.ArenaRemoveAsync(Opt(p, "place")),
			["arenaMajesticRejects"] = async (JsonElement? _) => await _bridge.ArenaMajesticRejectsAsync(),
			["arenaProtectRejects"] = async (JsonElement? p) => await _bridge.ArenaProtectRejectsAsync(Opt(p, "place") ?? "", (p.HasValue && p.GetValueOrDefault().TryGetProperty("files", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (from x in value2.EnumerateArray()
				select x.GetString() ?? "" into x
				where x.Length > 0
				select x).ToList() : new List<string>()),
			["billboardsCatalog"] = async (JsonElement? _) => await _bridge.BillboardsCatalogAsync(),
			["billboardsState"] = async (JsonElement? _) => await _bridge.BillboardsStateAsync(),
			["billboardsSaveDraft"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				await _bridge.BillboardsSaveDraftAsync(payload.Value.GetProperty("project").GetString() ?? "");
				return (object?)null;
			},
			["billboardsTextures"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				List<BillboardTextureRequestDto> requests = JsonSerializer.Deserialize<List<BillboardTextureRequestDto>>(payload.Value.GetProperty("requests").GetRawText(), new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? new List<BillboardTextureRequestDto>();
				return await _bridge.BillboardsTexturesAsync(requests);
			},
			["billboardsApply"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				return await _bridge.BillboardsApplyAsync(payload.Value.GetProperty("project").GetString() ?? "", Opt("workId"), Opt("workName"));
				string? Opt(string name)
				{
					if (!payload.Value.TryGetProperty(name, out var value2) || value2.ValueKind != JsonValueKind.String)
					{
						return null;
					}
					return value2.GetString();
				}
			},
			["billboardsRemove"] = async (JsonElement? _) => await _bridge.BillboardsRemoveAsync(),
			["clothingStatus"] = async (JsonElement? _) => await _bridge.ClothingStatusAsync(),
			["clothingImport"] = async (JsonElement? payload) => await _bridge.ClothingImportAsync((payload.HasValue && payload.GetValueOrDefault().TryGetProperty("paths", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (from x in value2.EnumerateArray()
				select x.GetString() ?? "" into x
				where x.Length > 0
				select x).ToArray() : null),
			["clothingWorks"] = async (JsonElement? _) => await _bridge.ClothingWorksAsync(),
			["clothingCreateWork"] = async (JsonElement? payload) => await _bridge.ClothingCreateWorkAsync(Opt(payload, "target") ?? throw new ArgumentException("target"), Opt(payload, "importId"), (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("itemIndex", out var value2) && value2.ValueKind == JsonValueKind.Number) ? new int?(value2.GetInt32()) : ((int?)null), Opt(payload, "letter"), Opt(payload, "name"), Opt(payload, "source"), Opt(payload, "colourMap")),
			["clothingCreateCombo"] = async (JsonElement? payload) => await _bridge.ClothingCreateComboAsync(Opt(payload, "target") ?? throw new ArgumentException("target"), Opt(payload, "parts") ?? throw new ArgumentException("parts"), Opt(payload, "name")),
			["clothingWorkSetColours"] = async (JsonElement? payload) => await _bridge.ClothingWorkSetColoursAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId"), Opt(payload, "colourMap") ?? throw new ArgumentException("colourMap")),
			["clothingWorkSetArms"] = async (JsonElement? payload) =>
			{
				JsonElement value2 = default;
				return await _bridge.ClothingWorkSetArmsAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId"), (payload?.TryGetProperty("noArms", out value2) ?? false) && value2.GetBoolean());
			},
			["clothingWorkSwap"] = async (JsonElement? payload) => await _bridge.ClothingWorkSwapAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId"), Opt(payload, "colourMap") ?? throw new ArgumentException("colourMap"), Opt(payload, "name")),
			["clothingWorkSetTexture"] = async (JsonElement? payload) => await _bridge.ClothingWorkSetTextureAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId"), Opt(payload, "letter") ?? throw new ArgumentException("letter"), Opt(payload, "png") ?? throw new ArgumentException("png")),
			["clothingPublish"] = async (JsonElement? payload) => await _bridge.ClothingPublishAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId")),
			["clothingCommunityInstall"] = async (JsonElement? payload) => await _bridge.ClothingCommunityInstallAsync(Opt(payload, "id") ?? throw new ArgumentException("id")),
			["clothingPresetInstall"] = async (JsonElement? payload) => await _bridge.ClothingPresetInstallAsync(Opt(payload, "id") ?? throw new ArgumentException("id")),
			["clothingCommunityRemove"] = async (JsonElement? payload) => await _bridge.ClothingCommunityRemoveAsync(Opt(payload, "id") ?? throw new ArgumentException("id")),
			["clothingWorkRename"] = async (JsonElement? payload) => await _bridge.ClothingWorkRenameAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId"), Opt(payload, "name") ?? ""),
			["clothingWorkDelete"] = async (JsonElement? payload) => await _bridge.ClothingWorkDeleteAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId")),
			["clothingApply"] = async (JsonElement? payload) => await _bridge.ClothingApplyAsync(Opt(payload, "workId"), OptionalBool(payload, "installed") ?? true),
			["clothingInstalled"] = async (JsonElement? _) => await _bridge.ClothingInstalledAsync(),
			["clothingEditSave"] = async (JsonElement? payload) => await _bridge.ClothingEditSaveAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId"), Opt(payload, "letter") ?? throw new ArgumentException("letter"), Opt(payload, "json") ?? throw new ArgumentException("json"), Opt(payload, "basePng") ?? throw new ArgumentException("basePng"), Opt(payload, "paintGz"), (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("images", out var value2) && value2.ValueKind == JsonValueKind.Object) ? value2.EnumerateObject().ToDictionary((JsonProperty p) => p.Name, (JsonProperty p) => p.Value.GetString() ?? "") : null),
			["clothingRemoveAll"] = async (JsonElement? _) => await _bridge.ClothingRemoveAllAsync(),
			["clothingMajesticRejects"] = async (JsonElement? _) => await _bridge.ClothingMajesticRejectsAsync(),
			["clothingHairSquash"] = async (JsonElement? _) => await _bridge.ClothingHairSquashAsync(),
			["clothingHairSquashSet"] = async (JsonElement? payload) => await _bridge.ClothingHairSquashSetAsync(OptionalBool(payload, "noSquash") ?? throw new ArgumentException("noSquash")),
			["gameFontsState"] = async (JsonElement? p) => await _bridge.GameFontsStateAsync(OptionalBool(p, "light") == true),
			["gameFontsInspect"] = async (JsonElement? payload) => await _bridge.GameFontsInspectAsync(Opt(payload, "path") ?? throw new ArgumentException("path")),
			["gameFontsInstall"] = async (JsonElement? payload) => await _bridge.GameFontsInstallAsync(Opt(payload, "request") ?? throw new ArgumentException("request")),
			["gameFontsRestore"] = async (JsonElement? _) => await _bridge.GameFontsRestoreAsync(),
			["overlayWorks"] = async (JsonElement? _) => await _bridge.OverlayWorksAsync(),
			["overlayCreate"] = async (JsonElement? payload) => await _bridge.OverlayCreateAsync(Opt(payload, "itemId") ?? throw new ArgumentException("itemId"), Opt(payload, "gender") ?? throw new ArgumentException("gender"), Opt(payload, "name")),
			["overlaySetTexture"] = async (JsonElement? payload) => await _bridge.OverlaySetTextureAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId"), Opt(payload, "image") ?? throw new ArgumentException("image")),
			["overlayRename"] = async (JsonElement? payload) => await _bridge.OverlayRenameAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId"), Opt(payload, "name") ?? throw new ArgumentException("name")),
			["overlayDelete"] = async (JsonElement? payload) => await _bridge.OverlayDeleteAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId")),
			["overlayApply"] = async (JsonElement? payload) => await _bridge.OverlayApplyAsync(Opt(payload, "workId"), OptionalBool(payload, "installed") ?? true),
			["overlaySwap"] = async (JsonElement? payload) => await _bridge.OverlaySwapAsync(Opt(payload, "itemId") ?? throw new ArgumentException("itemId"), Opt(payload, "gender") ?? throw new ArgumentException("gender"), Opt(payload, "sourceId") ?? throw new ArgumentException("sourceId"), Opt(payload, "sourceGender") ?? throw new ArgumentException("sourceGender"), Opt(payload, "name"), Opt(payload, "workId")),
			["overlayRemoveAll"] = async (JsonElement? payload) => await _bridge.OverlayRemoveAllAsync(Opt(payload, "kind")),
			["overlayBody"] = async (JsonElement? p) => await _bridge.OverlayBodyAsync(Opt(p, "gender") ?? ""),
			["animWorks"] = async (JsonElement? _) => await _bridge.AnimWorksAsync(),
			["animSave"] = async (JsonElement? payload) => await _bridge.AnimSaveAsync(Opt(payload, "target") ?? throw new ArgumentException("target"), Opt(payload, "source") ?? throw new ArgumentException("source"), Opt(payload, "name")),
			["animRename"] = async (JsonElement? payload) => await _bridge.AnimRenameAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId"), Opt(payload, "name") ?? throw new ArgumentException("name")),
			["animDelete"] = async (JsonElement? payload) => await _bridge.AnimDeleteAsync(Opt(payload, "workId") ?? throw new ArgumentException("workId")),
			["animApply"] = async (JsonElement? payload) => await _bridge.AnimApplyAsync(Opt(payload, "workId"), OptionalBool(payload, "installed") ?? true),
			["animRemoveAll"] = async (JsonElement? _) => await _bridge.AnimRemoveAllAsync(),
			["animPreview"] = async (JsonElement? p) => await _bridge.AnimPreviewAsync(Opt(p, "key") ?? throw new ArgumentException("key"), Opt(p, "gender") ?? "m"),
			["vegetationState"] = async (JsonElement? _) => await _bridge.VegetationStateAsync(),
			["vegetationIndex"] = async (JsonElement? payload) => await _bridge.VegetationIndexAsync(OptionalBool(payload, "rebuild") == true),
			["vegetationScene"] = async (JsonElement? payload) => await _bridge.VegetationSceneAsync(Opt(payload, "locationId") ?? ""),
			["vegetationSheets"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				List<VegetationSheetRequestDto> items = ((payload.Value.TryGetProperty("items", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (value2.Deserialize<List<VegetationSheetRequestDto>>(JsonOptions) ?? new List<VegetationSheetRequestDto>()) : new List<VegetationSheetRequestDto>());
				int size = ((payload.Value.TryGetProperty("size", out var value3) && value3.TryGetInt32(out var value4)) ? value4 : 256);
				return await _bridge.VegetationSheetsAsync(items, size);
			},
			["vegetationEstimate"] = async (JsonElement? payload) => await _bridge.VegetationEstimateAsync(Opt(payload, "project") ?? ""),
			["vegetationApply"] = async (JsonElement? payload) => await _bridge.VegetationApplyAsync(Opt(payload, "project") ?? ""),
			["vegetationCancel"] = async (JsonElement? _) =>
			{
				await _bridge.VegetationCancelAsync();
				return (object?)null;
			},
			["vegetationRemove"] = async (JsonElement? _) => await _bridge.VegetationRemoveAsync(),
			["vegetationDraftSave"] = async (JsonElement? payload) =>
			{
				await _bridge.VegetationDraftSaveAsync(Opt(payload, "project") ?? "");
				return (object?)null;
			},
			["vegetationWorksList"] = async (JsonElement? _) => await _bridge.VegetationWorksListAsync(),
			["vegetationWorkSave"] = async (JsonElement? payload) => await _bridge.VegetationWorkSaveAsync(Opt(payload, "id"), Opt(payload, "name") ?? "", Opt(payload, "project") ?? "", Opt(payload, "coverBase64")),
			["vegetationWorkDelete"] = async (JsonElement? payload) => await _bridge.VegetationWorkDeleteAsync(Opt(payload, "id") ?? ""),
			["minimapWorkDelete"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				await _bridge.MinimapWorkDeleteAsync(payload.Value.GetProperty("id").GetString() ?? "");
				return (object?)null;
			},
			["minimapWorkShare"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string userId = payload.Value.GetProperty("userId").GetString() ?? "";
				return await _bridge.MinimapWorkShareAsync(userId, payload.Value.GetProperty("id").GetString() ?? "");
			},
			["minimapWorkImport"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				return await _bridge.MinimapWorkImportAsync(payload.Value.GetProperty("code").GetString() ?? "");
			},
			["minimapStoreLogoImage"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string dataUrl = payload.Value.GetProperty("dataUrl").GetString() ?? throw new ArgumentException("dataUrl required");
				return await _bridge.MinimapStoreLogoImageAsync(dataUrl);
			},
			["minimapApplyTweaks"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				MinimapTweaksDto tweaks = JsonSerializer.Deserialize<MinimapTweaksDto>(payload.Value.GetProperty("tweaks").GetRawText(), new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? throw new ArgumentException("tweaks required");
				return await _bridge.MinimapApplyTweaksAsync(tweaks);
			},
			["minimapGpsInfo"] = async (JsonElement? _) => await _bridge.MinimapGpsInfoAsync(),
			["minimapRangeGet"] = async (JsonElement? payload) => await _bridge.MinimapRangeGetAsync(Opt(payload, "reduxId"), Opt(payload, "versionId")),
			["minimapRadarPreviewGlb"] = async (JsonElement? payload) =>
			{
				IAppBridge bridge = _bridge;
				int probeOnly;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty("probeOnly", out var value2))
					{
						probeOnly = ((value2.ValueKind == JsonValueKind.True) ? 1 : 0);
						goto IL_00d2;
					}
				}
				probeOnly = 0;
				goto IL_00d2;
				IL_00d2:
				return await bridge.MinimapRadarPreviewGlbAsync((byte)probeOnly != 0, Opt(payload, "reduxId"), Opt(payload, "versionId"));
			},
			["pauseMapZoomGet"] = async (JsonElement? _) => await _bridge.PauseMapZoomGetAsync(),
			["pauseMapZoomApply"] = async (JsonElement? payload) =>
			{
				IAppBridge bridge = _bridge;
				double distance;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty("distance", out var value2) && value2.TryGetDouble(out var value3))
					{
						distance = value3;
						goto IL_00bd;
					}
				}
				distance = 1.0;
				goto IL_00bd;
				IL_00bd:
				return await bridge.PauseMapZoomApplyAsync(distance);
			},
			["pauseMapPreview"] = async (JsonElement? payload) =>
			{
				IAppBridge bridge = _bridge;
				int probeOnly;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty("probeOnly", out var value2))
					{
						probeOnly = ((value2.ValueKind == JsonValueKind.True) ? 1 : 0);
						goto IL_00b2;
					}
				}
				probeOnly = 0;
				goto IL_00b2;
				IL_00b2:
				return await bridge.PauseMapPreviewAsync((byte)probeOnly != 0);
			},
			["minimapGpsIconPreview"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string text = ((payload.Value.TryGetProperty("icon", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				string pngPath = ((payload.Value.TryGetProperty("pngPath", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				return await _bridge.MinimapGpsIconPreviewAsync(text ?? "stock", pngPath);
			},
			["minimapGpsRouteCompare"] = async (JsonElement? payload) => await _bridge.MinimapGpsRouteCompareAsync(!payload.HasValue || payload.Value.ValueKind != JsonValueKind.Object || !payload.Value.TryGetProperty("keepClosed", out var value2) || value2.ValueKind != JsonValueKind.False),
			["minimapMarkerPresets"] = async (JsonElement? _) => await _bridge.MinimapMarkerPresetsAsync(),
			["minimapMarkerArt"] = async (JsonElement? payload) =>
			{
				MinimapMarkersDto markers = null;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty("markers", out var value2) && value2.ValueKind == JsonValueKind.Object)
					{
						markers = JsonSerializer.Deserialize<MinimapMarkersDto>(value2.GetRawText(), new JsonSerializerOptions
						{
							PropertyNameCaseInsensitive = true
						});
					}
				}
				return await _bridge.MinimapMarkerArtAsync(markers, Opt(payload, "base"));
			},
			["minimapLiveHudShot"] = async (JsonElement? _) => await _bridge.MinimapLiveHudShotAsync(),
			["minimapBaseHudShot"] = async (JsonElement? payload) => await _bridge.MinimapBaseHudShotAsync(Opt(payload, "kind") ?? "", Opt(payload, "id") ?? ""),
			["minimapMarkersToolGet"] = async (JsonElement? payload) =>
			{
				IAppBridge bridge = _bridge;
				int probe;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty("probe", out var value2))
					{
						probe = ((value2.ValueKind == JsonValueKind.True) ? 1 : 0);
						goto IL_00b2;
					}
				}
				probe = 0;
				goto IL_00b2;
				IL_00b2:
				return await bridge.MinimapMarkersToolGetAsync((byte)probe != 0);
			},
			["minimapMarkersToolApply"] = async (JsonElement? payload) =>
			{
				MinimapMarkersToolDto settings = null;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty("settings", out var value2) && value2.ValueKind == JsonValueKind.Object)
					{
						settings = JsonSerializer.Deserialize<MinimapMarkersToolDto>(value2.GetRawText(), new JsonSerializerOptions
						{
							PropertyNameCaseInsensitive = true
						});
					}
				}
				return await _bridge.MinimapMarkersToolApplyAsync(settings);
			},
			["minimapWorldMarkPreview"] = async (JsonElement? payload) =>
			{
				IAppBridge bridge = _bridge;
				int ours;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty("ours", out var value2))
					{
						ours = ((value2.ValueKind == JsonValueKind.True) ? 1 : 0);
						goto IL_00b2;
					}
				}
				ours = 0;
				goto IL_00b2;
				IL_00b2:
				return await bridge.MinimapWorldMarkPreviewAsync((byte)ours != 0);
			},
			["minimapMarkerMine"] = async (JsonElement? _) => await _bridge.MinimapMarkerMineAsync(),
			["minimapMarkerSaveMine"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				MinimapMarkersDto markers = JsonSerializer.Deserialize<MinimapMarkersDto>(payload.Value.GetProperty("markers").GetRawText(), new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? throw new ArgumentException("markers required");
				return await _bridge.MinimapMarkerSaveMineAsync(Str("name") ?? "", markers, Str("basePresetId"), Str("id"));
				string? Str(string k)
				{
					if (!payload.Value.TryGetProperty(k, out var value2) || value2.ValueKind != JsonValueKind.String)
					{
						return null;
					}
					return value2.GetString();
				}
			},
			["minimapMarkerDeleteMine"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				await _bridge.MinimapMarkerDeleteMineAsync(payload.Value.GetProperty("id").GetString() ?? "");
				return true;
			},
			["minimapDetectRings"] = async (JsonElement? payload) => await _bridge.MinimapDetectRingsAsync(payload.HasValue && payload.Value.ValueKind == JsonValueKind.Object && payload.Value.TryGetProperty("quick", out var value2) && value2.ValueKind == JsonValueKind.True),
			["minimapGetFontState"] = async (JsonElement? _) => await _bridge.MinimapGetFontStateAsync(),
			["minimapGetFontOptions"] = async (JsonElement? _) => await _bridge.MinimapGetFontOptionsAsync(),
			["minimapOwnFontAdd"] = async (JsonElement? payload) => await _bridge.MinimapOwnFontAddAsync(Opt(payload, "path") ?? throw new ArgumentException("path")),
			["minimapOwnFontList"] = async (JsonElement? _) => await _bridge.MinimapOwnFontListAsync(),
			["mapOwnFontList"] = async (JsonElement? _) => await _bridge.MapOwnFontListAsync(),
			["otherGetArchiveFingerprint"] = async (JsonElement? _) => await _bridge.OtherGetArchiveFingerprintAsync(),
			["gameProcessesRunning"] = async (JsonElement? _) => await _bridge.GameProcessesRunningAsync(),
			["gameProcessesClose"] = async (JsonElement? _) => await _bridge.GameProcessesCloseAsync(),
			["hotSwapGetStatus"] = async (JsonElement? _) => await _bridge.HotSwapGetStatusAsync(),
			["hotSwapSetEnabled"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				int? method = null;
				if (payload.HasValue && payload.Value.TryGetProperty("method", out var value3) && value3.ValueKind == JsonValueKind.Number && value3.TryGetInt32(out var value4))
				{
					method = value4;
				}
				return await _bridge.HotSwapSetEnabledAsync(enabled, method);
			},
			["hotSwapArmNow"] = async (JsonElement? _) => await _bridge.HotSwapArmNowAsync(),
			["hotSwapDisarmNow"] = async (JsonElement? _) => await _bridge.HotSwapDisarmNowAsync(),
			["hotSwapRebuild"] = async (JsonElement? _) => await _bridge.HotSwapRebuildAsync(),
			["hotSwapGetLog"] = async (JsonElement? payload) =>
			{
				int tailKb = 64;
				if (payload.HasValue && payload.Value.TryGetProperty("tailKb", out var value2) && value2.ValueKind == JsonValueKind.Number && value2.TryGetInt32(out var value3))
				{
					tailKb = value3;
				}
				return await _bridge.HotSwapGetLogAsync(tailKb);
			},
			["downloadGetLog"] = async (JsonElement? payload) =>
			{
				int tailKb = 64;
				if (payload.HasValue && payload.Value.TryGetProperty("tailKb", out var value2) && value2.ValueKind == JsonValueKind.Number && value2.TryGetInt32(out var value3))
				{
					tailKb = value3;
				}
				return await _bridge.DownloadGetLogAsync(tailKb);
			},
			["featureGetLog"] = async (JsonElement? payload) =>
			{
				int tailKb = 64;
				if (payload.HasValue && payload.Value.TryGetProperty("tailKb", out var value2) && value2.ValueKind == JsonValueKind.Number && value2.TryGetInt32(out var value3))
				{
					tailKb = value3;
				}
				return await _bridge.FeatureGetLogAsync(tailKb);
			},
			["reduxDeferMinimapReapplyOnce"] = async (JsonElement? _) =>
			{
				await _bridge.ReduxDeferMinimapReapplyOnceAsync();
				return (object?)null;
			},
			["minimapInstallFont"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string gfxPath = payload.Value.GetProperty("path").GetString() ?? throw new ArgumentException("path required");
				string slot = ((payload.Value.TryGetProperty("slot", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				return await _bridge.MinimapInstallFontAsync(gfxPath, slot);
			},
			["minimapRestoreFont"] = async (JsonElement? _) => await _bridge.MinimapRestoreFontAsync(),
			["reduxDeferArmorReapplyOnce"] = async (JsonElement? _) =>
			{
				await _bridge.ReduxDeferArmorReapplyOnceAsync();
				return (object?)null;
			},
			["reduxDeferFastJoinReapplyOnce"] = async (JsonElement? _) =>
			{
				await _bridge.ReduxDeferFastJoinReapplyOnceAsync();
				return (object?)null;
			},
			["minimapRestoreVanilla"] = async (JsonElement? _) => await _bridge.MinimapRestoreVanillaAsync(),
			["otherSetZalazy"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				string server = ((payload.HasValue && payload.Value.TryGetProperty("server", out var value3) && value3.ValueKind == JsonValueKind.String) ? (value3.GetString() ?? "gta5rp") : "gta5rp");
				return await _bridge.OtherSetZalazyAsync(enabled, server);
			},
			["otherGetZalazy"] = async (JsonElement? _) => await _bridge.OtherGetZalazyAsync(),
			["otherSetZapretki"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				string server = ((payload.HasValue && payload.Value.TryGetProperty("server", out var value3) && value3.ValueKind == JsonValueKind.String) ? (value3.GetString() ?? "gta5rp") : "gta5rp");
				return await _bridge.OtherSetZapretkiAsync(enabled, server);
			},
			["otherGetZapretki"] = async (JsonElement? _) => await _bridge.OtherGetZapretkiAsync(),
			["otherDetectOverlays"] = async (JsonElement? _) => await _bridge.OtherDetectOverlaysAsync(),
			["otherRemoveForeignOverlay"] = async (JsonElement? payload) =>
			{
				string kind = ((payload.HasValue && payload.Value.TryGetProperty("kind", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "zalazy") : "zalazy");
				bool includeRedux = payload.HasValue && payload.Value.TryGetProperty("includeRedux", out var value3) && value3.ValueKind == JsonValueKind.True;
				return await _bridge.OtherRemoveForeignOverlayAsync(kind, includeRedux);
			},
			["otherSetFastJoin"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				return await _bridge.OtherSetFastJoinAsync(enabled);
			},
			["otherGetFastJoin"] = async (JsonElement? _) => await _bridge.OtherGetFastJoinAsync(),
			["otherGetFastJoinStatus"] = async (JsonElement? _) => await _bridge.OtherGetFastJoinStatusAsync(),
			["reduxBundledFeatures"] = async (JsonElement? payload) =>
			{
				string reduxId = ((payload.HasValue && payload.Value.TryGetProperty("reduxId", out var value2)) ? (value2.GetString() ?? "") : "");
				string versionId = ((payload.HasValue && payload.Value.TryGetProperty("versionId", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				return await _bridge.ReduxBundledFeaturesAsync(reduxId, versionId);
			},
			["otherSetGreenZone"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				string color = ((payload.HasValue && payload.Value.TryGetProperty("color", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				double? opacity = ((payload.HasValue && payload.Value.TryGetProperty("opacity", out var value4) && value4.ValueKind == JsonValueKind.Number) ? new double?(value4.GetDouble()) : ((double?)null));
				double? glow = ((payload.HasValue && payload.Value.TryGetProperty("glow", out var value5) && value5.ValueKind == JsonValueKind.Number) ? new double?(value5.GetDouble()) : ((double?)null));
				return await _bridge.OtherSetGreenZoneAsync(enabled, color, opacity, glow);
			},
			["otherGetGreenZone"] = async (JsonElement? _) => await _bridge.OtherGetGreenZoneAsync(),
			["otherGetGreenZoneLook"] = async (JsonElement? _) => await _bridge.OtherGetGreenZoneLookAsync(),
			["otherSetMcl"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				string variant = ((payload.HasValue && payload.Value.TryGetProperty("variant", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				return await _bridge.OtherSetMclAsync(enabled, variant);
			},
			["otherGetMcl"] = async (JsonElement? _) => await _bridge.OtherGetMclAsync(),
			["otherGetMclVariant"] = async (JsonElement? _) => await _bridge.OtherGetMclVariantAsync(),
			["otherSetGpsRoutes"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				return await _bridge.OtherSetGpsRoutesAsync(enabled);
			},
			["otherGetGpsRoutes"] = async (JsonElement? _) => await _bridge.OtherGetGpsRoutesAsync(),
			["otherRemoveForeignGpsRoutes"] = async (JsonElement? _) => await _bridge.OtherRemoveForeignGpsRoutesAsync(),
			["otherSetCaptZones"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				string variant = ((payload.HasValue && payload.Value.TryGetProperty("variant", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				return await _bridge.OtherSetCaptZonesAsync(enabled, variant);
			},
			["otherGetCaptZones"] = async (JsonElement? _) => await _bridge.OtherGetCaptZonesAsync(),
			["wheelSmokeLookGet"] = async (JsonElement? _) => await _bridge.WheelSmokeLookGetAsync(),
			["wheelSmokeLookApply"] = async (JsonElement? payload) =>
			{
				WheelSmokeLookDto look = ((payload.HasValue && payload.Value.TryGetProperty("look", out var value2) && value2.ValueKind == JsonValueKind.Object) ? JsonSerializer.Deserialize<WheelSmokeLookDto>(value2.GetRawText(), JsonOptions) : null);
				return await _bridge.WheelSmokeLookApplyAsync(look);
			},
			["captZonesEditorGet"] = async (JsonElement? _) => await _bridge.CaptZonesEditorGetAsync(),
			["captZonesEditorApply"] = async (JsonElement? payload) =>
			{
				CaptZonesLookDto look = ((payload.HasValue && payload.Value.TryGetProperty("look", out var value2) && value2.ValueKind == JsonValueKind.Object) ? JsonSerializer.Deserialize<CaptZonesLookDto>(value2.GetRawText(), JsonOptions) : null);
				string variant = ((payload.HasValue && payload.Value.TryGetProperty("variant", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				return await _bridge.CaptZonesEditorApplyAsync(look, variant);
			},
			["otherRemoveForeignCaptZones"] = async (JsonElement? payload) =>
			{
				bool includeRedux = payload.HasValue && payload.Value.TryGetProperty("includeRedux", out var value2) && value2.ValueKind == JsonValueKind.True;
				return await _bridge.OtherRemoveForeignCaptZonesAsync(includeRedux);
			},
			["otherSetMatkaZones"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				string color = ((payload.HasValue && payload.Value.TryGetProperty("color", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				double? opacity = ((payload.HasValue && payload.Value.TryGetProperty("opacity", out var value4) && value4.ValueKind == JsonValueKind.Number) ? new double?(value4.GetDouble()) : ((double?)null));
				double? glow = ((payload.HasValue && payload.Value.TryGetProperty("glow", out var value5) && value5.ValueKind == JsonValueKind.Number) ? new double?(value5.GetDouble()) : ((double?)null));
				return await _bridge.OtherSetMatkaZonesAsync(enabled, color, opacity, glow);
			},
			["otherGetMatkaZones"] = async (JsonElement? _) => await _bridge.OtherGetMatkaZonesAsync(),
			["scheduleGet"] = async (JsonElement? _) => await _bridge.ScheduleGetAsync(),
			["scheduleApply"] = async (JsonElement? payload) =>
			{
				string workJson = ((payload.HasValue && payload.Value.TryGetProperty("work", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "") : "");
				string sheetPngBase = ((payload.HasValue && payload.Value.TryGetProperty("sheet", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				return await _bridge.ScheduleApplyAsync(workJson, sheetPngBase);
			},
			["scheduleRemove"] = async (JsonElement? _) => await _bridge.ScheduleRemoveAsync(),
			["billboardsPlaceScene"] = async (JsonElement? payload) => await _bridge.BillboardsPlaceSceneAsync(Opt(payload, "boardId") ?? throw new ArgumentException("boardId required")),
			["timecyclePlaces"] = async (JsonElement? _) => await _bridge.TimecyclePlacesAsync(),
			["timecyclePlaceScene"] = async (JsonElement? payload) => await _bridge.TimecyclePlaceSceneAsync(Opt(payload, "spotId") ?? throw new ArgumentException("spotId required")),
			["scheduleScenePlaces"] = async (JsonElement? _) => await _bridge.ScheduleScenePlacesAsync(),
			["schedulePlaceScene"] = async (JsonElement? payload) => await _bridge.SchedulePlaceSceneAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["scheduleCustomScene"] = async (JsonElement? payload) =>
			{
				IAppBridge bridge = _bridge;
				if (!payload.HasValue || !payload.Value.TryGetProperty("place", out var value2) || value2.ValueKind != JsonValueKind.Object)
				{
					throw new ArgumentException("place required");
				}
				return await bridge.ScheduleCustomSceneAsync(JsonSerializer.Deserialize<SchedulePlaceDto>(value2.GetRawText(), JsonOptions) ?? throw new ArgumentException("place required"));
			},
			["otherGetTweaks"] = async (JsonElement? _) => await _bridge.OtherGetTweaksAsync(),
			["otherSetTweak"] = async (JsonElement? payload) =>
			{
				string id = ((payload.HasValue && payload.Value.TryGetProperty("id", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "") : "");
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value3) && value3.ValueKind == JsonValueKind.True;
				string level = ((payload.HasValue && payload.Value.TryGetProperty("level", out var value4) && value4.ValueKind == JsonValueKind.String) ? value4.GetString() : null);
				return await _bridge.OtherSetTweakAsync(id, enabled, level);
			},
			["otherRemoveForeignTweak"] = async (JsonElement? payload) =>
			{
				string id = ((payload.HasValue && payload.Value.TryGetProperty("id", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "") : "");
				return await _bridge.OtherRemoveForeignTweakAsync(id);
			},
			["otherDayNightSky"] = async (JsonElement? payload) =>
			{
				string knownHash = ((payload.HasValue && payload.Value.TryGetProperty("knownHash", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				return await _bridge.OtherDayNightSkyAsync(knownHash);
			},
			["reduxMclInfo"] = async (JsonElement? _) => await _bridge.ReduxMclInfoAsync(),
			["reduxMclPeek"] = async (JsonElement? payload) =>
			{
				string reduxId = ((payload.HasValue && payload.Value.TryGetProperty("reduxId", out var value2)) ? (value2.GetString() ?? "") : "");
				string versionId = ((payload.HasValue && payload.Value.TryGetProperty("versionId", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				return await _bridge.ReduxMclPeekAsync(reduxId, versionId);
			},
			["reduxMclNextInstall"] = async (JsonElement? payload) =>
			{
				string reduxId = ((payload.HasValue && payload.Value.TryGetProperty("reduxId", out var value2)) ? (value2.GetString() ?? "") : "");
				bool analog = payload.HasValue && payload.Value.TryGetProperty("analog", out var value3) && value3.ValueKind == JsonValueKind.True;
				bool off = payload.HasValue && payload.Value.TryGetProperty("off", out var value4) && value4.ValueKind == JsonValueKind.True;
				await _bridge.ReduxMclNextInstallAsync(reduxId, analog, off);
				return true;
			},
			["reduxMclChoose"] = async (JsonElement? payload) =>
			{
				bool analog = payload.HasValue && payload.Value.TryGetProperty("analog", out var value2) && value2.ValueKind == JsonValueKind.True;
				bool off = payload.HasValue && payload.Value.TryGetProperty("off", out var value3) && value3.ValueKind == JsonValueKind.True;
				return await _bridge.ReduxMclChooseAsync(analog, off);
			},
			["otherSetMiamiOpt"] = async (JsonElement? payload) =>
			{
				bool main = payload.HasValue && payload.Value.TryGetProperty("main", out var value2) && value2.ValueKind == JsonValueKind.True;
				bool tex = payload.HasValue && payload.Value.TryGetProperty("tex", out var value3) && value3.ValueKind == JsonValueKind.True;
				return await _bridge.OtherSetMiamiOptAsync(main, tex, OptionalBool(payload, "reduxOpt"));
			},
			["otherGetMiamiOpt"] = async (JsonElement? _) => await _bridge.OtherGetMiamiOptAsync(),
			["optMyList"] = (JsonElement? _) => My(async (IMyOptBridge m) => await m.OptMyListAsync()),
			["optMySave"] = (JsonElement? payload) => My(async (IMyOptBridge m) => await m.OptMySaveAsync(((payload.HasValue && payload.GetValueOrDefault().TryGetProperty("recipe", out var value2)) ? value2.Deserialize<MyOptRecipeDto>(JsonOptions) : null) ?? throw new ArgumentException("recipe required"))),
			["optMyDelete"] = (JsonElement? payload) => My(async (IMyOptBridge m) => await m.OptMyDeleteAsync(Opt(payload, "id") ?? "")),
			["optMyScan"] = (JsonElement? payload) => My(async (IMyOptBridge m) => await m.OptMyScanAsync((payload.HasValue && payload.GetValueOrDefault().TryGetProperty("base", out var value2) && value2.ValueKind == JsonValueKind.Object) ? value2.Deserialize<MyOptBaseDto>(JsonOptions) : null)),
			["optMyInstall"] = (JsonElement? payload) => My(async (IMyOptBridge m) => await m.OptMyInstallAsync(Opt(payload, "id") ?? throw new ArgumentException("id required"))),
			["optMyRemove"] = (JsonElement? _) => My(async (IMyOptBridge m) => await m.OptMyRemoveAsync()),
			["waterEdGet"] = (JsonElement? _) => Water(async (IWaterEditorBridge w) => await w.WaterEdGetAsync()),
			["waterEdPlaces"] = (JsonElement? _) => Water(async (IWaterEditorBridge w) => await w.WaterEdPlacesAsync()),
			["waterEdPlaceScene"] = (JsonElement? payload) => Water(async (IWaterEditorBridge w) => await w.WaterEdPlaceSceneAsync(Opt(payload, "spotId") ?? throw new ArgumentException("spotId required"))),
			["waterEdApply"] = (JsonElement? payload) => Water(async (IWaterEditorBridge w) => await w.WaterEdApplyAsync(((payload.HasValue && payload.GetValueOrDefault().TryGetProperty("project", out var value2) && value2.ValueKind == JsonValueKind.Object) ? value2.Deserialize<WaterEdProjectDto>(JsonOptions) : null) ?? throw new ArgumentException("project required"), Opt(payload, "name"))),
			["waterEdRemove"] = (JsonElement? _) => Water(async (IWaterEditorBridge w) => await w.WaterEdRemoveAsync()),
			["waterEdVanilla"] = (JsonElement? _) => Water(async (IWaterEditorBridge w) => await w.WaterEdVanillaAsync()),
			["optLayersList"] = (JsonElement? _) => Layers(async (IOptLayersBridge l) => await l.OptLayersListAsync()),
			["optLayerEstimate"] = (JsonElement? payload) => Layers(async (IOptLayersBridge l) => await l.OptLayerEstimateAsync(Opt(payload, "id") ?? throw new ArgumentException("id required"))),
			["optLayerInstall"] = (JsonElement? payload) => Layers(async (IOptLayersBridge l) => await l.OptLayerInstallAsync(Opt(payload, "id") ?? throw new ArgumentException("id required"))),
			["optLayerRemove"] = (JsonElement? payload) => Layers(async (IOptLayersBridge l) => await l.OptLayerRemoveAsync(Opt(payload, "id") ?? throw new ArgumentException("id required"))),
			["optReduxIndex"] = async (JsonElement? _) => await _bridge.OptReduxIndexAsync(),
			["optReduxCurrent"] = async (JsonElement? _) => await _bridge.OptReduxCurrentAsync(),
			["optReduxRemove"] = async (JsonElement? _) => await _bridge.OptReduxRemoveAsync(),
			["optReduxInstall"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string reduxId = payload.Value.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				string versionId = payload.Value.GetProperty("versionId").GetString() ?? throw new ArgumentException("versionId required");
				string displayName = ((payload.Value.TryGetProperty("displayName", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				return await _bridge.OptReduxInstallAsync(reduxId, versionId, displayName);
			},
			["otherSetMiamiOptPrefs"] = async (JsonElement? payload) =>
			{
				bool main = payload.HasValue && payload.Value.TryGetProperty("main", out var value2) && value2.ValueKind == JsonValueKind.True;
				bool tex = payload.HasValue && payload.Value.TryGetProperty("tex", out var value3) && value3.ValueKind == JsonValueKind.True;
				await _bridge.OtherSetMiamiOptPrefsAsync(main, tex, OptionalBool(payload, "reduxOpt"));
				return true;
			},
			["otherSetCarLogos"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				return await _bridge.OtherSetCarLogosAsync(enabled);
			},
			["otherGetCarLogos"] = async (JsonElement? payload) =>
			{
				bool quick = payload.HasValue && payload.Value.TryGetProperty("quick", out var value2) && value2.ValueKind == JsonValueKind.True;
				return await _bridge.OtherGetCarLogosAsync(quick);
			},
			["otherSetNoDirt"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				return await _bridge.OtherSetNoDirtAsync(enabled);
			},
			["otherGetNoDirt"] = async (JsonElement? _) => await _bridge.OtherGetNoDirtAsync(),
			["otherSetProstrel"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				return await _bridge.OtherSetProstrelAsync(enabled);
			},
			["otherGetProstrel"] = async (JsonElement? _) => await _bridge.OtherGetProstrelAsync(),
			["prostrelGetLook"] = async (JsonElement? _) => await _bridge.ProstrelGetLookAsync(),
			["prostrelSetLook"] = async (JsonElement? payload) =>
			{
				ProstrelLookDto look = ((payload.HasValue && payload.Value.TryGetProperty("look", out var value2) && value2.ValueKind == JsonValueKind.Object) ? JsonSerializer.Deserialize<ProstrelLookDto>(value2.GetRawText(), JsonOptions) : null);
				return await _bridge.ProstrelSetLookAsync(look);
			},
			["otherSetRukzak"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				return await _bridge.OtherSetRukzakAsync(enabled);
			},
			["otherGetRukzak"] = async (JsonElement? _) => await _bridge.OtherGetRukzakAsync(),
			["otherGetBackpackStatus"] = async (JsonElement? _) => await _bridge.OtherGetBackpackStatusAsync(),
			["otherApplyBackpack"] = async (JsonElement? payload) =>
			{
				string action = ((payload.HasValue && payload.Value.TryGetProperty("action", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "remove") : "remove");
				return await _bridge.OtherApplyBackpackAsync(action);
			},
			["otherSetSmoke"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				return await _bridge.OtherSetSmokeAsync(enabled);
			},
			["otherGetSmoke"] = async (JsonElement? _) => await _bridge.OtherGetSmokeAsync(),
			["otherGetSmokeStatus"] = async (JsonElement? _) => await _bridge.OtherGetSmokeStatusAsync(),
			["otherGetTracerOwn"] = async (JsonElement? _) => await _bridge.OtherGetTracerOwnAsync(),
			["otherSetTracerOwn"] = async (JsonElement? payload) =>
			{
				string mode = ((payload.HasValue && payload.Value.TryGetProperty("mode", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				return await _bridge.OtherSetTracerOwnAsync(mode);
			},
			["otherGetTracerOwnWanted"] = async (JsonElement? _) => await _bridge.OtherGetTracerOwnWantedAsync(),
			["otherSetTracerOwnWanted"] = async (JsonElement? payload) =>
			{
				string mode = ((payload.HasValue && payload.Value.TryGetProperty("mode", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				return await _bridge.OtherSetTracerOwnWantedAsync(mode);
			},
			["otherSetNoTracer"] = async (JsonElement? payload) =>
			{
				bool enabled = payload.HasValue && payload.Value.TryGetProperty("enabled", out var value2) && value2.ValueKind == JsonValueKind.True;
				string[] categories = null;
				if (payload.HasValue && payload.Value.TryGetProperty("categories", out var value3) && value3.ValueKind == JsonValueKind.Array)
				{
					categories = (from x in value3.EnumerateArray()
						where x.ValueKind == JsonValueKind.String
						select x.GetString()).ToArray();
				}
				bool keepSnipers = payload.HasValue && payload.Value.TryGetProperty("keepSnipers", out var value4) && value4.ValueKind == JsonValueKind.True;
				return await _bridge.OtherSetNoTracerAsync(enabled, categories, keepSnipers);
			},
			["otherGetNoTracer"] = async (JsonElement? _) => await _bridge.OtherGetNoTracerAsync(),
			["otherSetTracerStudio"] = async (JsonElement? payload) =>
			{
				string settings = ((payload.HasValue && payload.Value.TryGetProperty("settings", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				return await _bridge.OtherSetTracerStudioAsync(settings);
			},
			["otherGetTracerStudio"] = async (JsonElement? _) => await _bridge.OtherGetTracerStudioAsync(),
			["improvementsList"] = async (JsonElement? _) => await _bridge.ImprovementsListAsync(),
			["improvementInstall"] = async (JsonElement? payload) =>
			{
				string text = ((payload.HasValue && payload.Value.TryGetProperty("id", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				if (string.IsNullOrWhiteSpace(text))
				{
					throw new ArgumentException("id required");
				}
				return await _bridge.ImprovementInstallAsync(text);
			},
			["improvementRemove"] = async (JsonElement? payload) =>
			{
				string text = ((payload.HasValue && payload.Value.TryGetProperty("id", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				if (string.IsNullOrWhiteSpace(text))
				{
					throw new ArgumentException("id required");
				}
				return await _bridge.ImprovementRemoveAsync(text);
			},
			["bigMapList"] = async (JsonElement? _) => await _bridge.BigMapListAsync(),
			["bigMapGetState"] = async (JsonElement? _) => await _bridge.BigMapGetStateAsync(),
			["bigMapInstall"] = async (JsonElement? payload) =>
			{
				string text = ((payload.HasValue && payload.Value.TryGetProperty("id", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				if (string.IsNullOrWhiteSpace(text))
				{
					throw new ArgumentException("id required");
				}
				return await _bridge.BigMapInstallAsync(text);
			},
			["bigMapUninstall"] = async (JsonElement? _) => await _bridge.BigMapUninstallAsync(),
			["bigMapPreviewGlb"] = async (JsonElement? payload) =>
			{
				string text = ((payload.HasValue && payload.Value.TryGetProperty("id", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				if (string.IsNullOrWhiteSpace(text))
				{
					throw new ArgumentException("id required");
				}
				return await _bridge.BigMapPreviewGlbAsync(text);
			},
			["mapCreatorPrepare"] = async (JsonElement? payload) =>
			{
				string baseId = "vanilla";
				bool addLabels = false;
				bool addZones = false;
				bool removeLabels = false;
				bool removeZones = false;
				string labelsDonorId = null;
				string zonesDonorId = null;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.TryGetProperty("baseId", out var value2) && value2.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value2.GetString()))
					{
						baseId = value2.GetString();
					}
					addLabels = valueOrDefault.TryGetProperty("addLabels", out var value3) && value3.ValueKind == JsonValueKind.True;
					addZones = valueOrDefault.TryGetProperty("addZones", out var value4) && value4.ValueKind == JsonValueKind.True;
					removeLabels = valueOrDefault.TryGetProperty("removeLabels", out var value5) && value5.ValueKind == JsonValueKind.True;
					removeZones = valueOrDefault.TryGetProperty("removeZones", out var value6) && value6.ValueKind == JsonValueKind.True;
					if (valueOrDefault.TryGetProperty("labelsDonorId", out var value7) && value7.ValueKind == JsonValueKind.String)
					{
						labelsDonorId = value7.GetString();
					}
					if (valueOrDefault.TryGetProperty("zonesDonorId", out var value8) && value8.ValueKind == JsonValueKind.String)
					{
						zonesDonorId = value8.GetString();
					}
				}
				return await _bridge.MapCreatorPrepareAsync(baseId, addLabels, addZones, removeLabels, removeZones, labelsDonorId, zonesDonorId);
			},
			["mapCreatorInstall"] = async (JsonElement? payload) =>
			{
				(Dictionary<string, string>, string, string, List<MapCreatorPhotoDto>, List<MapCreatorStrokeDto>, bool, MapCreatorReliefDto, List<string>, List<MapCreatorLabelEraseDto>) tuple = ParseMapCreatorDrawing(payload);
				string userMapId = ((payload.HasValue && payload.GetValueOrDefault().TryGetProperty("userMapId", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				return await _bridge.MapCreatorInstallAsync(tuple.Item1, tuple.Item2, tuple.Item3, tuple.Item4, tuple.Item5, tuple.Item6, userMapId, tuple.Item7, tuple.Item8, tuple.Item9);
			},
			["mapCreatorPreviewGlb"] = async (JsonElement? payload) =>
			{
				string cacheKey = ((payload.HasValue && payload.GetValueOrDefault().TryGetProperty("cacheKey", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? string.Empty) : string.Empty);
				bool flag = payload.HasValue && payload.GetValueOrDefault().TryGetProperty("probeOnly", out var value3) && value3.ValueKind == JsonValueKind.True;
				(Dictionary<string, string>, string, string, List<MapCreatorPhotoDto>, List<MapCreatorStrokeDto>, bool, MapCreatorReliefDto, List<string>, List<MapCreatorLabelEraseDto>) tuple = ParseMapCreatorDrawing(flag ? ((JsonElement?)null) : payload);
				return await _bridge.MapCreatorPreviewGlbAsync(cacheKey, flag, tuple.Item1, tuple.Item2, tuple.Item4, tuple.Item5, tuple.Item6, tuple.Item7, tuple.Item8, tuple.Item9);
			},
			["userMapList"] = async (JsonElement? _) => await _bridge.UserMapListAsync(),
			["userMapMine"] = async (JsonElement? _) => await _bridge.UserMapMineAsync(),
			["userMapGet"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.UserMapGetAsync(id);
			},
			["userMapSave"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("userMapSave payload required");
				}
				JsonElement p = payload.GetValueOrDefault();
				if (!p.TryGetProperty("recipe", out var value2) || value2.ValueKind != JsonValueKind.Object)
				{
					throw new ArgumentException("recipe required");
				}
				JsonElement value3;
				return await _bridge.UserMapSaveAsync(Str("id"), Str("name") ?? string.Empty, Str("baseId") ?? "vanilla", value2.Clone(), Str("coverBase64"), p.TryGetProperty("publish", out value3) && value3.ValueKind == JsonValueKind.True);
				string? Str(string k)
				{
					if (!p.TryGetProperty(k, out var value4) || value4.ValueKind != JsonValueKind.String)
					{
						return null;
					}
					return value4.GetString();
				}
			},
			["userMapPublish"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("userMapPublish payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				string id = valueOrDefault.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				JsonElement value2;
				return await _bridge.UserMapPublishAsync(id, valueOrDefault.TryGetProperty("publish", out value2) && value2.ValueKind == JsonValueKind.True);
			},
			["userMapDelete"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.UserMapDeleteAsync(id);
			},
			["userMapIncrementDownloads"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				await _bridge.UserMapIncrementDownloadsAsync(id);
				return true;
			},
			["getCurrentReticleInfo"] = async (JsonElement? _) => await _bridge.GetCurrentReticleInfoAsync(),
			["majesticCrosshairPack"] = async (JsonElement? _) => await _bridge.MajesticCrosshairPackAsync(),
			["majesticPacks"] = async (JsonElement? _) => await _bridge.MajesticPacksAsync(),
			["reduxApplyReticle"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string source = payload.Value.GetProperty("source").GetString() ?? throw new ArgumentException("source required");
				string id = payload.Value.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				string displayName = null;
				if (payload.Value.TryGetProperty("displayName", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					displayName = value2.GetString();
				}
				return await _bridge.ReduxApplyReticleAsync(source, id, displayName);
			},
			["reduxResetCustomization"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string part = payload.Value.GetProperty("part").GetString() ?? throw new ArgumentException("part required");
				return await _bridge.ReduxResetCustomizationAsync(part);
			},
			["componentRestoreStock"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string part = payload.Value.GetProperty("part").GetString() ?? throw new ArgumentException("part required");
				return await _bridge.ComponentRestoreStockAsync(part);
			},
			["reticleApplyCustom"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				ReticleSpecDto spec = JsonSerializer.Deserialize<ReticleSpecDto>(payload.Value.GetProperty("spec").GetRawText(), new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? throw new ArgumentException("spec invalid");
				return await _bridge.ReticleApplyCustomAsync(spec);
			},
			["knkShare"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string userId = payload.Value.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				ReticleSpecDto spec = JsonSerializer.Deserialize<ReticleSpecDto>(payload.Value.GetProperty("spec").GetRawText(), new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? throw new ArgumentException("spec invalid");
				return await _bridge.KnkShareAsync(userId, spec);
			},
			["knkFetch"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string code = payload.Value.GetProperty("code").GetString() ?? throw new ArgumentException("code required");
				return await _bridge.KnkFetchAsync(code);
			},
			["builderWorksList"] = async (JsonElement? _) => await _bridge.BuilderWorksListAsync(),
			["builderWorkSave"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string id = ((payload.Value.TryGetProperty("id", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				string name = payload.Value.GetProperty("name").GetString() ?? "";
				string recipeJson = payload.Value.GetProperty("recipeJson").GetString() ?? throw new ArgumentException("recipeJson required");
				return await _bridge.BuilderWorkSaveAsync(id, name, recipeJson);
			},
			["builderWorkDelete"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				await _bridge.BuilderWorkDeleteAsync(payload.Value.GetProperty("id").GetString() ?? "");
				return (object?)null;
			},
			["builderRecipeShare"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string userId = payload.Value.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				string recipeJson = payload.Value.GetProperty("recipeJson").GetString() ?? throw new ArgumentException("recipeJson required");
				return await _bridge.BuilderRecipeShareAsync(userId, recipeJson);
			},
			["timecycleVanillaPack"] = async (JsonElement? _) => await _bridge.TimecycleVanillaPackAsync(),
			["timecycleProBase"] = async (JsonElement? payload) => await _bridge.TimecycleProBaseAsync(Opt(payload, "kind") ?? "vanilla", Opt(payload, "donorReduxId"), Opt(payload, "donorVersionId")),
			["timecycleWorksList"] = async (JsonElement? _) => await _bridge.TimecycleWorksListAsync(),
			["timecycleWorkSave"] = async (JsonElement? payload) => await _bridge.TimecycleWorkSaveAsync(Opt(payload, "id"), Opt(payload, "name") ?? "", Opt(payload, "work") ?? throw new ArgumentException("work required")),
			["timecycleWorkDelete"] = async (JsonElement? payload) => await _bridge.TimecycleWorkDeleteAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["timecycleStudioState"] = async (JsonElement? _) => await _bridge.TimecycleStudioStateAsync(),
			["timecycleStudioApply"] = async (JsonElement? payload) => await _bridge.TimecycleStudioApplyAsync(Opt(payload, "work") ?? throw new ArgumentException("work required"), Opt(payload, "name")),
			["timecycleStudioRemove"] = async (JsonElement? _) => await _bridge.TimecycleStudioRemoveAsync(),
			["timecycleHatCatalog"] = async (JsonElement? _) => await _bridge.TimecycleHatCatalogAsync(),
			["builderRecipeFetch"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string code = payload.Value.GetProperty("code").GetString() ?? throw new ArgumentException("code required");
				return await _bridge.BuilderRecipeFetchAsync(code);
			},
			["legitCheckRedux"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string reduxId = payload.Value.GetProperty("reduxId").GetString() ?? throw new ArgumentException("reduxId required");
				string versionId = ((payload.Value.TryGetProperty("versionId", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				return await _bridge.LegitCheckReduxAsync(reduxId, versionId);
			},
			["legitCheckUpdateRpf"] = async (JsonElement? payload) =>
			{
				string rpfPath = ((payload.HasValue && payload.Value.TryGetProperty("rpfPath", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
				return await _bridge.LegitCheckUpdateRpfAsync(rpfPath);
			},
			["legitReportShare"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string userId = payload.Value.GetProperty("userId").GetString() ?? throw new ArgumentException("userId required");
				LegitReportDto report = JsonSerializer.Deserialize<LegitReportDto>(payload.Value.GetProperty("report").GetRawText(), new JsonSerializerOptions
				{
					PropertyNameCaseInsensitive = true
				}) ?? throw new ArgumentException("report invalid");
				return await _bridge.LegitReportShareAsync(userId, report);
			},
			["legitReportFetch"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string code = payload.Value.GetProperty("code").GetString() ?? throw new ArgumentException("code required");
				return await _bridge.LegitReportFetchAsync(code);
			},
			["getCurrentSoundPackInfo"] = async (JsonElement? _) => await _bridge.GetCurrentSoundPackInfoAsync(),
			["getInstalledSoundPacks"] = async (JsonElement? _) => await _bridge.GetInstalledSoundPacksAsync(),
			["soundPackInstall"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string libraryId = payload.Value.GetProperty("libraryId").GetString() ?? throw new ArgumentException("libraryId required");
				string displayName = null;
				if (payload.Value.TryGetProperty("displayName", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					displayName = value2.GetString();
				}
				List<(string, string)> list = null;
				if (payload.Value.TryGetProperty("excludedGuns", out var value3) && value3.ValueKind == JsonValueKind.Array)
				{
					list = new List<(string, string)>();
					foreach (JsonElement item11 in value3.EnumerateArray())
					{
						if (item11.ValueKind == JsonValueKind.Object)
						{
							string text = ((item11.TryGetProperty("weapon", out var value4) && value4.ValueKind == JsonValueKind.String) ? value4.GetString() : null);
							string text2 = ((item11.TryGetProperty("mode", out var value5) && value5.ValueKind == JsonValueKind.String) ? value5.GetString() : null);
							if (!string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(text2))
							{
								list.Add((text, text2));
							}
						}
					}
				}
				return await _bridge.SoundPackInstallAsync(libraryId, displayName, list);
			},
			["soundPackUninstall"] = async (JsonElement? payload) =>
			{
				string packId = null;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object && valueOrDefault.TryGetProperty("packId", out var value2) && value2.ValueKind == JsonValueKind.String)
					{
						packId = value2.GetString();
					}
				}
				return await _bridge.SoundPackUninstallAsync(packId);
			},
			["gunSoundGuns"] = async (JsonElement? _) => await _bridge.GunSoundGunsAsync(),
			["gunSoundVariants"] = async (JsonElement? _) => await _bridge.GunSoundVariantsAsync(),
			["gunImagesCache"] = async (JsonElement? payload) =>
			{
				List<string> urls = ((payload.HasValue && payload.GetValueOrDefault().TryGetProperty("urls", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (from e in value2.EnumerateArray()
					select e.GetString() ?? string.Empty).Take(128).ToList() : new List<string>());
				return await _bridge.GunImagesCacheAsync(urls);
			},
			["gunSoundStatus"] = async (JsonElement? _) => await _bridge.GunSoundStatusAsync(),
			["gunSoundPreviewUrl"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("gunSoundPreviewUrl payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				string weaponKey = Opt(valueOrDefault, "weaponKey") ?? throw new ArgumentException("weaponKey required");
				int burst = ((valueOrDefault.TryGetProperty("burst", out var value2) && value2.ValueKind == JsonValueKind.Number && value2.TryGetInt32(out var value3)) ? value3 : 0);
				return await _bridge.GunSoundPreviewUrlAsync(weaponKey, Opt(valueOrDefault, "mode") ?? "normal", ParseGunSoundRef(valueOrDefault, "ref"), burst, Opt(valueOrDefault, "tail"), Opt(valueOrDefault, "listen"), ParseGunSoundEdit(valueOrDefault, "edit"));
			},
			["gunSoundMixPreviewUrl"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("gunSoundMixPreviewUrl payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				string text = Opt(valueOrDefault, "weaponKey") ?? throw new ArgumentException("weaponKey required");
				int burst = ((valueOrDefault.TryGetProperty("burst", out var value2) && value2.ValueKind == JsonValueKind.Number && value2.TryGetInt32(out var value3)) ? value3 : 0);
				if (!ParseGunSoundSelection(valueOrDefault, "selection").TryGetValue(text, out GunSoundSelectionEntryDto value4))
				{
					throw new ArgumentException("selection[weaponKey] required");
				}
				return await _bridge.GunSoundMixPreviewUrlAsync(text, Opt(valueOrDefault, "mode") ?? "normal", value4, burst, Opt(valueOrDefault, "tail"), Opt(valueOrDefault, "listen"));
			},
			["gunSoundLayers"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("gunSoundLayers payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				return await _bridge.GunSoundLayersAsync(Opt(valueOrDefault, "weaponKey") ?? throw new ArgumentException("weaponKey required"), Opt(valueOrDefault, "mode") ?? "normal");
			},
			["gunSoundApply"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("gunSoundApply payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				return await _bridge.GunSoundApplyAsync(ParseGunSoundSelection(valueOrDefault, "selection"), Opt(valueOrDefault, "packId"), Opt(valueOrDefault, "packName"));
			},
			["gunSoundRemove"] = async (JsonElement? _) => await _bridge.GunSoundRemoveAsync(),
			["gunSoundSlots"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("gunSoundSlots payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				return await _bridge.GunSoundSlotsAsync(Opt(valueOrDefault, "weaponKey") ?? throw new ArgumentException("weaponKey required"));
			},
			["gunSoundSfxApply"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("gunSoundSfxApply payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				Dictionary<string, GunSoundRefDto> dictionary = new Dictionary<string, GunSoundRefDto>(StringComparer.OrdinalIgnoreCase);
				if (valueOrDefault.TryGetProperty("waves", out var value2) && value2.ValueKind == JsonValueKind.Object)
				{
					foreach (JsonProperty item12 in value2.EnumerateObject())
					{
						if (item12.Value.ValueKind == JsonValueKind.Object)
						{
							string text = Opt(item12.Value, "kind");
							if (text != null)
							{
								string text2 = Opt(item12.Value, "id");
								if (text2 != null)
								{
									dictionary[item12.Name] = new GunSoundRefDto(text, text2);
								}
							}
						}
					}
				}
				bool autoFix = !valueOrDefault.TryGetProperty("autoFix", out var value3) || value3.ValueKind != JsonValueKind.False;
				return await _bridge.GunSoundSfxApplyAsync(dictionary, autoFix, Opt(valueOrDefault, "packId"), Opt(valueOrDefault, "packName"));
			},
			["gunSoundSfxRemove"] = async (JsonElement? _) => await _bridge.GunSoundSfxRemoveAsync(),
			["hitSoundsStatus"] = async (JsonElement? _) => await _bridge.HitSoundsStatusAsync(),
			["hitSoundsStock"] = async (JsonElement? payload) => await _bridge.HitSoundsStockAsync(Opt(payload, "part") ?? throw new ArgumentException("part required"), OptInt(payload, "burst") ?? 1),
			["hitSoundsApply"] = async (JsonElement? payload) =>
			{
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object)
					{
						List<HitSoundPartInputDto> parts = ((valueOrDefault.TryGetProperty("parts", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (value2.Deserialize<List<HitSoundPartInputDto>>(JsonOptions) ?? new List<HitSoundPartInputDto>()) : new List<HitSoundPartInputDto>());
						return await _bridge.HitSoundsApplyAsync(parts, Opt(valueOrDefault, "design"));
					}
				}
				throw new ArgumentException("hitSoundsApply payload required");
			},
			["hitSoundsRemove"] = async (JsonElement? _) => await _bridge.HitSoundsRemoveAsync(),
			["gunSoundMySounds"] = async (JsonElement? _) => await _bridge.GunSoundMySoundsAsync(),
			["gunSoundMySoundSave"] = async (JsonElement? payload) =>
			{
				object obj;
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object)
					{
						obj = valueOrDefault.Deserialize<GunSoundMySoundSaveInputDto>(JsonOptions);
						goto IL_0047;
					}
				}
				obj = null;
				goto IL_0047;
				IL_0047:
				GunSoundMySoundSaveInputDto gunSoundMySoundSaveInputDto = (GunSoundMySoundSaveInputDto)obj;
				return await _bridge.GunSoundMySoundSaveAsync(gunSoundMySoundSaveInputDto ?? throw new ArgumentException("gunSoundMySoundSave payload required"));
			},
			["gunSoundMySoundDelete"] = async (JsonElement? payload) => await _bridge.GunSoundMySoundDeleteAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["gunSoundDraftGet"] = async (JsonElement? _) => await _bridge.GunSoundDraftGetAsync(),
			["gunSoundDraftSave"] = async (JsonElement? payload) =>
			{
				if (payload.HasValue)
				{
					JsonElement valueOrDefault = payload.GetValueOrDefault();
					if (valueOrDefault.ValueKind == JsonValueKind.Object)
					{
						return await _bridge.GunSoundDraftSaveAsync(new GunSoundDraftDto(Opt(valueOrDefault, "name") ?? string.Empty, Opt(valueOrDefault, "description") ?? string.Empty, ParseGunSoundSelection(valueOrDefault, "selection"), Opt(valueOrDefault, "editingPackId"), Opt(valueOrDefault, "updatedAt") ?? string.Empty));
					}
				}
				throw new ArgumentException("draft required");
			},
			["gunSoundPacks"] = async (JsonElement? _) => await _bridge.GunSoundPacksAsync(),
			["gunSoundPacksMine"] = async (JsonElement? _) => await _bridge.GunSoundPacksMineAsync(),
			["gunSoundPackSave"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("gunSoundPackSave payload required");
				}
				JsonElement valueOrDefault = payload.GetValueOrDefault();
				return await _bridge.GunSoundPackSaveAsync(new GunSoundPackSaveInputDto(Opt(valueOrDefault, "id"), Opt(valueOrDefault, "name") ?? string.Empty, Opt(valueOrDefault, "description") ?? string.Empty, ParseGunSoundSelection(valueOrDefault, "selection")));
			},
			["gunSoundPackPublish"] = async (JsonElement? payload) => await _bridge.GunSoundPackPublishAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["gunSoundPackUnpublish"] = async (JsonElement? payload) => await _bridge.GunSoundPackUnpublishAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["gunSoundPackDelete"] = async (JsonElement? payload) => await _bridge.GunSoundPackDeleteAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["gunSoundPackLike"] = async (JsonElement? payload) =>
			{
				string id = Opt(payload, "id") ?? throw new ArgumentException("id required");
				bool like = payload.HasValue && payload.GetValueOrDefault().TryGetProperty("like", out var value2) && value2.ValueKind == JsonValueKind.True;
				return await _bridge.GunSoundPackLikeAsync(id, like);
			},
			["gunSoundPackLikedIds"] = async (JsonElement? _) => await _bridge.GunSoundPackLikedIdsAsync(),
			["gunSoundPackReport"] = async (JsonElement? payload) => await _bridge.GunSoundPackReportAsync(Opt(payload, "id") ?? throw new ArgumentException("id required"), Opt(payload, "reason") ?? string.Empty),
			["gunSoundPackInstall"] = async (JsonElement? payload) => await _bridge.GunSoundPackInstallAsync(Opt(payload, "id") ?? throw new ArgumentException("id required")),
			["userBuildListMyPending"] = async (JsonElement? payload) =>
			{
				string authorUserId = payload?.GetProperty("authorUserId").GetString() ?? throw new ArgumentException("authorUserId required");
				return await _bridge.UserBuildListMyPendingAsync(authorUserId);
			},
			["userBuildResubmit"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.UserBuildResubmitAsync(id);
			},
			["gtaPresetsList"] = async (JsonElement? payload) =>
			{
				string search = null;
				if (payload.HasValue && payload.Value.TryGetProperty("search", out var value2) && value2.ValueKind != JsonValueKind.Null)
				{
					search = value2.GetString();
				}
				return await _bridge.GtaPresetsListAsync(search);
			},
			["gtaPresetGet"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.GtaPresetGetAsync(id);
			},
			["gtaPresetApply"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.GtaPresetApplyAsync(id);
			},
			["gtaPresetApplyEdited"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
				if (payload.Value.TryGetProperty("overrides", out var value2) && value2.ValueKind == JsonValueKind.Object)
				{
					foreach (JsonProperty item13 in value2.EnumerateObject())
					{
						dictionary[item13.Name] = ((item13.Value.ValueKind == JsonValueKind.String) ? (item13.Value.GetString() ?? string.Empty) : item13.Value.GetRawText());
					}
				}
				return await _bridge.GtaPresetApplyEditedAsync(id, dictionary);
			},
			["gtaSettingsApplyFromUrl"] = async (JsonElement? payload) =>
			{
				string xmlUrl = payload?.GetProperty("xmlUrl").GetString() ?? throw new ArgumentException("xmlUrl required");
				return await _bridge.GtaSettingsApplyFromUrlAsync(xmlUrl);
			},
			["gtaPresetDetectInstalled"] = async (JsonElement? payload) =>
			{
				string hintPresetId = null;
				if (payload.HasValue && payload.Value.TryGetProperty("hintPresetId", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					hintPresetId = value2.GetString();
				}
				return await _bridge.GtaPresetDetectInstalledAsync(hintPresetId);
			},
			["gtaPresetIncrementDownloads"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.GtaPresetIncrementDownloadsAsync(id);
			},
			["gtaPresetReactionsGet"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string presetId = payload.Value.GetProperty("presetId").GetString() ?? throw new ArgumentException("presetId required");
				string userId = (payload.Value.TryGetProperty("userId", out var value2) ? (value2.GetString() ?? "") : "");
				return await _bridge.GtaPresetReactionsGetAsync(presetId, userId);
			},
			["gtaPresetReactionSet"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string presetId = payload.Value.GetProperty("presetId").GetString() ?? throw new ArgumentException("presetId required");
				int @int = payload.Value.GetProperty("reaction").GetInt32();
				return await _bridge.GtaPresetReactionSetAsync(presetId, @int);
			},
			["gtaInstallCounts"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				string eventType = payload.Value.GetProperty("eventType").GetString() ?? throw new ArgumentException("eventType required");
				return await _bridge.GtaInstallCountsAsync(eventType);
			},
			["accountStats"] = async (JsonElement? _) => await _bridge.AccountStatsGetAsync(),
			["gtaSettingsRead"] = async (JsonElement? _) => await _bridge.GtaSettingsReadAsync(),
			["gtaSettingsOwnInfo"] = async (JsonElement? _) => await _bridge.GtaSettingsOwnInfoAsync(),
			["gtaSettingsRestoreOwn"] = async (JsonElement? _) => await _bridge.GtaSettingsRestoreOwnAsync(),
			["optimizationCatalogGet"] = async (JsonElement? _) => await _bridge.OptimizationCatalogGetAsync(),
			["optimizationStateGet"] = async (JsonElement? _) => await _bridge.OptimizationStateGetAsync(),
			["optimizationApply"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("selections required");
				}
				List<OptimizationSelectionDto> selections = (from e in payload.GetValueOrDefault().GetProperty("selections").EnumerateArray()
					select new OptimizationSelectionDto(e.GetProperty("groupKey").GetString() ?? throw new ArgumentException("groupKey required"), (e.TryGetProperty("optionIdx", out var value2) && value2.ValueKind != JsonValueKind.Null) ? new int?(value2.GetInt32()) : ((int?)null))).ToList();
				return await _bridge.OptimizationApplyAsync(selections);
			},
			["optimizationResolveFromPreset"] = async (JsonElement? payload) =>
			{
				string presetId = payload?.GetProperty("presetId").GetString() ?? throw new ArgumentException("presetId required");
				return await _bridge.OptimizationResolveFromPresetAsync(presetId);
			},
			["gtaSettingsAnalyzeModel"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				GtaSettingsModelDto model = payload.Value.Deserialize<GtaSettingsModelDto>(JsonOptions) ?? throw new ArgumentException("could not parse model");
				return await _bridge.GtaSettingsAnalyzeModelAsync(model);
			},
			["gtaSettingsWrite"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				GtaSettingsModelDto model = payload.Value.Deserialize<GtaSettingsModelDto>(JsonOptions) ?? throw new ArgumentException("could not parse model");
				return await _bridge.GtaSettingsWriteAsync(model);
			},
			["gtaSettingsDefaults"] = async (JsonElement? _) => await _bridge.GtaSettingsDefaultsAsync(),
			["gtaPresetReadModel"] = async (JsonElement? payload) =>
			{
				string presetId = payload?.GetProperty("presetId").GetString() ?? throw new ArgumentException("presetId required");
				return await _bridge.GtaPresetReadModelAsync(presetId);
			},
			["gtaCustomSettingsList"] = async (JsonElement? _) => await _bridge.GtaCustomSettingsListAsync(),
			["gtaCustomSettingSave"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("payload required");
				}
				JsonElement value2 = payload.Value;
				string id = ((value2.TryGetProperty("id", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
				string name = value2.GetProperty("name").GetString() ?? "";
				GtaSettingsModelDto model = value2.GetProperty("model").Deserialize<GtaSettingsModelDto>(JsonOptions) ?? throw new ArgumentException("could not parse model");
				bool flag = value2.TryGetProperty("screenChosen", out var value4);
				if (flag)
				{
					JsonValueKind valueKind = value4.ValueKind;
					bool flag2 = valueKind - 5 <= JsonValueKind.Object;
					flag = flag2;
				}
				bool? screenChosen = (flag ? new bool?(value4.GetBoolean()) : ((bool?)null));
				return await _bridge.GtaCustomSettingSaveAsync(id, name, model, screenChosen);
			},
			["gtaCustomSettingDuplicate"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				string copyName = payload.Value.GetProperty("copyName").GetString() ?? "";
				return await _bridge.GtaCustomSettingDuplicateAsync(id, copyName);
			},
			["gtaCustomSettingDelete"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				await _bridge.GtaCustomSettingDeleteAsync(id);
				return (object?)null;
			},
			["gtaCustomSettingApply"] = async (JsonElement? payload) =>
			{
				string id = payload?.GetProperty("id").GetString() ?? throw new ArgumentException("id required");
				return await _bridge.GtaCustomSettingApplyAsync(id);
			},
			["gtaSettingsResetToStock"] = async (JsonElement? _) => await _bridge.GtaSettingsResetToStockAsync(),
			["gtaCustomSettingInstalled"] = async (JsonElement? _) => await _bridge.GtaCustomSettingInstalledAsync(),
			["mirrorSetOverride"] = async (JsonElement? payload) =>
			{
				string choice = payload?.GetProperty("choice").GetString();
				await _bridge.MirrorSetOverrideAsync(choice);
				return (object?)null;
			},
			["mirrorProbe"] = async (JsonElement? payload) =>
			{
				string choice = payload?.GetProperty("choice").GetString();
				return await _bridge.MirrorProbeAsync(choice);
			},
			["zapretApplyWhitelist"] = async (JsonElement? payload) =>
			{
				string zapretRootPath = payload?.GetProperty("path").GetString() ?? throw new ArgumentException("path required");
				return await _bridge.ZapretApplyWhitelistAsync(zapretRootPath);
			},
			["zapretDetect"] = async (JsonElement? payload) =>
			{
				string zapretRootPath = null;
				if (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("path", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					zapretRootPath = value2.GetString();
				}
				return await _bridge.ZapretDetectAsync(zapretRootPath);
			},
			["rendererEnsureInstalled"] = async (JsonElement? _) => await _bridge.RendererEnsureInstalledAsync(),
			["rendererProbe"] = async (JsonElement? _) => await _bridge.RendererProbeAsync(),
			["rendererTestRender"] = async (JsonElement? _) => await _bridge.RendererTestRenderAsync(),
			["rendererForceReinstall"] = async (JsonElement? _) => await _bridge.RendererForceReinstallAsync(),
			["jreEnsureInstalled"] = async (JsonElement? _) => await _bridge.JreEnsureInstalledAsync(),
			["bypassTestRun"] = async (JsonElement? payload) => await BypassTester.RunAsync((BypassTester.Strategy)(payload?.GetProperty("strategyId").GetInt32() ?? 0)),
			["networkDoctorRun"] = async (JsonElement? payload) =>
			{
				string text = null;
				if (payload.HasValue && payload.Value.TryGetProperty("url", out var value2))
				{
					text = value2.GetString();
				}
				if (text == null)
				{
					text = AppBridge.LastProblemDownloadUrl;
				}
				return await NetworkDoctor.RunAsync(text);
			},
			["networkDoctorQuota"] = (JsonElement? _) => Task.FromResult((object)NetworkDoctorQuota.Get()),
			["serverRegionGet"] = async (JsonElement? _) => await _bridge.ServerRegionGetAsync(),
			["serverRegionSet"] = async (JsonElement? payload) =>
			{
				string region = payload?.GetProperty("region").GetString() ?? throw new ArgumentException("region required");
				await _bridge.ServerRegionSetAsync(region);
				return (object?)null;
			},
			["serverRegionPing"] = async (JsonElement? _) => await _bridge.ServerRegionPingAsync(),
			["downloadSourceGet"] = async (JsonElement? _) => await _bridge.DownloadSourceGetAsync(),
			["downloadSourceSet"] = async (JsonElement? payload) =>
			{
				string source = payload?.GetProperty("source").GetString() ?? throw new ArgumentException("source required");
				await _bridge.DownloadSourceSetAsync(source);
				return (object?)null;
			},
			["downloadSourceEvaluateEu"] = async (JsonElement? payload) =>
			{
				string zapretRootPath = null;
				if (payload.HasValue && payload.Value.TryGetProperty("zapretRootPath", out var value2))
				{
					zapretRootPath = value2.GetString();
				}
				return await _bridge.DownloadSourceEvaluateEuAsync(zapretRootPath);
			},
			["ruStorageGet"] = async (JsonElement? _) => await _bridge.RuStorageGetAsync(),
			["ruStorageSet"] = async (JsonElement? payload) =>
			{
				string choice = payload?.GetProperty("choice").GetString() ?? throw new ArgumentException("choice required");
				return await _bridge.RuStorageSetAsync(choice);
			},
			["ruStorageMeasure"] = async (JsonElement? _) => await _bridge.RuStorageMeasureAsync(),
			["graphicsGetCapabilities"] = async (JsonElement? _) => await _bridge.GraphicsGetCapabilitiesAsync(),
			["reshadeGetStatus"] = async (JsonElement? _) => await _bridge.ReshadeGetStatusAsync(),
			["reshadeInstall"] = async (JsonElement? payload) =>
			{
				string preset = null;
				if (payload.HasValue && payload.Value.TryGetProperty("preset", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					preset = value2.GetString();
				}
				return await _bridge.ReshadeInstallAsync(preset);
			},
			["reshadeUninstall"] = async (JsonElement? _) => await _bridge.ReshadeUninstallAsync(),
			["reshadeOpenFolder"] = async (JsonElement? _) => await _bridge.ReshadeOpenFolderAsync(),
			["reshadeSetOverlayKey"] = async (JsonElement? payload) =>
			{
				JsonElement p = payload ?? throw new ArgumentException("vk required");
				int @int = p.GetProperty("vk").GetInt32();
				return await _bridge.ReshadeSetOverlayKeyAsync(@int, Flag("ctrl"), Flag("shift"), Flag("alt"));
				bool Flag(string name)
				{
					if (p.TryGetProperty(name, out var value2))
					{
						return value2.ValueKind == JsonValueKind.True;
					}
					return false;
				}
			},
			["dlss5GetStatus"] = async (JsonElement? _) => await _bridge.Dlss5GetStatusAsync(),
			["dlss5Install"] = async (JsonElement? payload) =>
			{
				string nrDllPath = null;
				if (payload.HasValue && payload.Value.TryGetProperty("nrDllPath", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					nrDllPath = value2.GetString();
				}
				return await _bridge.Dlss5InstallAsync(nrDllPath);
			},
			["dlss5Uninstall"] = async (JsonElement? _) => await _bridge.Dlss5UninstallAsync(),
			["graphicsInstallAll"] = async (JsonElement? _) => await _bridge.GraphicsInstallAllAsync(),
			["graphicsUninstallAll"] = async (JsonElement? _) => await _bridge.GraphicsUninstallAllAsync(),
			["dlss5BrowseForDll"] = async (JsonElement? _) => await _bridge.Dlss5BrowseForDllAsync(),
			["smoothMotionGetStatus"] = async (JsonElement? _) => await _bridge.SmoothMotionGetStatusAsync(),
			["smoothMotionSet"] = async (JsonElement? payload) =>
			{
				if (!payload.HasValue)
				{
					throw new ArgumentException("enabled required");
				}
				bool boolean = payload.GetValueOrDefault().GetProperty("enabled").GetBoolean();
				return await _bridge.SmoothMotionSetAsync(boolean);
			}
		};
	}

	internal static bool HotSwapBlocksMutations(out string msg)
	{
		msg = string.Empty;
		try
		{
			HotSwapMode hotSwapMode = HotSwapModeStore.Read();
			if (!hotSwapMode.Enabled || string.IsNullOrWhiteSpace(hotSwapMode.GtaRoot))
			{
				return false;
			}
			if (GameFileSwapper.ReadSet(hotSwapMode.GtaRoot).Count == 0)
			{
				msg = Loc.T("error.webview.rockstarModeImageLost") + Loc.T("error.webview.rebuildOrToggleMode");
				return true;
			}
			msg = Loc.T("error.webview.rockstarModeOnFilesClean") + Loc.T("error.webview.rockstarModeInstallWontStick") + Loc.T("error.webview.thenEnableModeAgain");
			return true;
		}
		catch
		{
			return false;
		}
	}

	private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
	{
		if (!IsTrustedSource(e.Source))
		{
			LogUntrustedSource(e.Source);
			return;
		}
		string raw;
		try { raw = e.TryGetWebMessageAsString(); }
		catch (Exception ex) { Send(new BridgeResponse(string.Empty, Ok: false, null, ex.Message)); return; }
		await DispatchTrustedMessageAsync(raw);
	}

	// Call only after the transport has authenticated the sender.
	internal async Task DispatchTrustedMessageAsync(string raw, Action<string>? reply = null)
	{
		string id = null;
		try
		{
			BridgeRequest request = JsonSerializer.Deserialize<BridgeRequest>(raw, JsonOptions);
			if ((object)request == null)
			{
				throw new InvalidOperationException("Empty bridge request");
			}
			id = request.Id;
			if (MaintenanceCommands.Contains(request.Command))
			{
				throw new InvalidOperationException("Section is under maintenance: " + request.Command);
			}
			if (!_handlers.TryGetValue(request.Command, out Func<JsonElement?, Task<object?>> handler))
			{
				throw new InvalidOperationException("Unknown command: " + request.Command);
			}
			if (CriticalCommands.Contains(request.Command) && !string.Equals(request.Command, "hotSwapSetEnabled", StringComparison.Ordinal) && !string.Equals(request.Command, "hotSwapArmNow", StringComparison.Ordinal) && !string.Equals(request.Command, "hotSwapDisarmNow", StringComparison.Ordinal) && !string.Equals(request.Command, "hotSwapRebuild", StringComparison.Ordinal) && !SettingsXmlCommands.Contains(request.Command) && HotSwapBlocksMutations(out string msg))
			{
				throw new InvalidOperationException(msg);
			}
			using (CriticalCommands.Contains(request.Command) ? CriticalOperationGuard.Enter() : null)
			{
				using (CoreFallback.BeginAction(request.Command))
				{
					using (CrashBreadcrumbs.Enter(request.Command))
					{
						long startedAt = Stopwatch.GetTimestamp();
						object data = await Task.Run(() => handler(request.Payload));
						if (CriticalCommands.Contains(request.Command))
						{
							GameChangeJournal.Record(request.Command, GameChangeJournal.LabelFromPayload(request.Payload));
						}
						Send(new BridgeResponse(id, Ok: true, data, null), request.Command, raw.Length, startedAt, reply);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Send(new BridgeResponse(id ?? string.Empty, Ok: false, null, ex.Message), null, 0, 0L, reply);
		}
	}

	private void Send(BridgeResponse response, string? command = null, int requestChars = 0, long startedAt = 0L, Action<string>? reply = null)
	{
		long timestamp = Stopwatch.GetTimestamp();
		string text = JsonSerializer.Serialize(response, JsonOptions);
		if (command != null)
		{
			BridgeStats.Record(command, requestChars, text.Length, startedAt, timestamp);
		}
		if (reply != null) reply(text);
		else PostJsonOnUiThread(text);
	}

	private static string LogClip(string? s)
	{
		if (s != null)
		{
			if (s.Length > 2000)
			{
				return s.Substring(0, 2000) + $" … [{s.Length:N0} симв.]";
			}
			return s;
		}
		return "";
	}

	private static bool IsTrustedSource(string? source)
	{
		if (!string.IsNullOrEmpty(source) && Uri.TryCreate(source, UriKind.Absolute, out Uri result))
		{
			return IsAppOrigin(result);
		}
		return false;
	}

	internal static bool IsAppOrigin(Uri uri)
	{
		string host = uri.Host;
		if (host.Equals("app.huntergraphics.local", StringComparison.OrdinalIgnoreCase))
		{
			if (uri.Scheme == Uri.UriSchemeHttps)
			{
				return uri.IsDefaultPort;
			}
			return false;
		}
		if (DevMode.Enabled && uri.Scheme == Uri.UriSchemeHttp && uri.Port == 5173)
		{
			if (!host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
			{
				return host.Equals("127.0.0.1", StringComparison.Ordinal);
			}
			return true;
		}
		return false;
	}

	private static void LogUntrustedSource(string? source)
	{
		if (Interlocked.Increment(ref _untrustedSourceLogged) <= 20)
		{
			string text;
			if (string.IsNullOrEmpty(source))
			{
				text = "<пусто>";
			}
			else
			{
				text = ((source.Length <= 200) ? source : (source.Substring(0, 200) + "…"));
			}
			SessionLog.Warn("bridge", "сообщение моста из чужого источника отклонено: " + text);
		}
	}

	internal static bool TryOpenExternalUrl(string? url, string origin)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result) || (result.Scheme != Uri.UriSchemeHttps && result.Scheme != Uri.UriSchemeHttp))
		{
			string text;
			if (url == null)
			{
				text = "<null>";
			}
			else
			{
				text = ((url.Length <= 200) ? url : (url.Substring(0, 200) + "…"));
			}
			SessionLog.Warn("links", origin + ": ссылка не открыта - не http/https: " + text);
			return false;
		}
		try
		{
			string fileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
			Process.Start(new ProcessStartInfo
			{
				FileName = fileName,
				Arguments = "\"" + result.AbsoluteUri + "\"",
				UseShellExecute = false
			})?.Dispose();
			return true;
		}
		catch (Exception ex)
		{
			SessionLog.Warn("links", $"{origin}: проводник не открыл ссылку {result.Host} ({ex.Message})");
			return false;
		}
	}

	private static (Dictionary<string, string> Colours, string? Sea, string? Name, List<MapCreatorPhotoDto> Photos, List<MapCreatorStrokeDto> Strokes, bool RemoveWater, MapCreatorReliefDto? Relief, List<string>? LayerOrder, List<MapCreatorLabelEraseDto>? LabelErase) ParseMapCreatorDrawing(JsonElement? payload)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		List<MapCreatorPhotoDto> list = new List<MapCreatorPhotoDto>();
		List<MapCreatorStrokeDto> list2 = new List<MapCreatorStrokeDto>();
		string item = null;
		string item2 = null;
		bool item3 = false;
		MapCreatorReliefDto item4 = null;
		List<string> item5 = null;
		List<MapCreatorLabelEraseDto> list3 = null;
		if (payload.HasValue)
		{
			JsonElement valueOrDefault = payload.GetValueOrDefault();
			if (valueOrDefault.TryGetProperty("labelErase", out var value) && value.ValueKind == JsonValueKind.Array)
			{
				list3 = new List<MapCreatorLabelEraseDto>();
				foreach (JsonElement item6 in value.EnumerateArray())
				{
					JsonElement it = item6;
					if (it.ValueKind != JsonValueKind.Object || !it.TryGetProperty("hulls", out var value2) || value2.ValueKind != JsonValueKind.Array)
					{
						continue;
					}
					List<float[]> list4 = new List<float[]>();
					foreach (JsonElement item7 in value2.EnumerateArray())
					{
						if (item7.ValueKind == JsonValueKind.Array)
						{
							list4.Add((from v in item7.EnumerateArray()
								where v.ValueKind == JsonValueKind.Number
								select v.GetSingle()).ToArray());
						}
					}
					if (list4.Count > 0)
					{
						list3.Add(new MapCreatorLabelEraseDto(list4, Zf("z0"), Zf("z1")));
					}
					float Zf(string k)
					{
						if (!it.TryGetProperty(k, out var value25) || value25.ValueKind != JsonValueKind.Number)
						{
							return 0f;
						}
						return value25.GetSingle();
					}
				}
			}
			if (valueOrDefault.TryGetProperty("layerOrder", out var value3) && value3.ValueKind == JsonValueKind.Array)
			{
				item5 = (from v in value3.EnumerateArray()
					where v.ValueKind == JsonValueKind.String
					select v.GetString()).ToList();
			}
			item3 = valueOrDefault.TryGetProperty("removeWater", out var value4) && value4.ValueKind == JsonValueKind.True;
			if (valueOrDefault.TryGetProperty("relief", out var value5) && value5.ValueKind == JsonValueKind.Object && value5.TryGetProperty("colour", out var value6) && value6.ValueKind == JsonValueKind.String)
			{
				item4 = new MapCreatorReliefDto(value6.GetString(), (value5.TryGetProperty("opacity", out var value7) && value7.ValueKind == JsonValueKind.Number) ? value7.GetDouble() : 1.0);
			}
			if (valueOrDefault.TryGetProperty("colours", out var value8) && value8.ValueKind == JsonValueKind.Object)
			{
				foreach (JsonProperty item8 in value8.EnumerateObject())
				{
					if (item8.Value.ValueKind == JsonValueKind.String)
					{
						dictionary[item8.Name] = item8.Value.GetString();
					}
				}
			}
			if (valueOrDefault.TryGetProperty("seaFill", out var value9) && value9.ValueKind == JsonValueKind.String)
			{
				item = value9.GetString();
			}
			if (valueOrDefault.TryGetProperty("name", out var value10) && value10.ValueKind == JsonValueKind.String)
			{
				item2 = value10.GetString();
			}
			if (valueOrDefault.TryGetProperty("photos", out var value11) && value11.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item9 in value11.EnumerateArray())
				{
					JsonElement it2 = item9;
					if (it2.ValueKind == JsonValueKind.Object)
					{
						string text = ((it2.TryGetProperty("imageBase64", out var value12) && value12.ValueKind == JsonValueKind.String) ? value12.GetString() : null);
						if (!string.IsNullOrEmpty(text))
						{
							float? z = ((it2.TryGetProperty("z", out var value13) && value13.ValueKind == JsonValueKind.Number) ? new float?(value13.GetSingle()) : ((float?)null));
							list.Add(new MapCreatorPhotoDto(text, F("centerX"), F("centerY"), F("width"), F("rotationDeg"), it2.TryGetProperty("aboveLabels", out var value14) && value14.ValueKind == JsonValueKind.True, (int)F("order"), z));
						}
					}
					float F(string k)
					{
						if (!it2.TryGetProperty(k, out var value25) || value25.ValueKind != JsonValueKind.Number)
						{
							return 0f;
						}
						return value25.GetSingle();
					}
				}
			}
			if (valueOrDefault.TryGetProperty("strokes", out var value15) && value15.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item10 in value15.EnumerateArray())
				{
					if (item10.ValueKind != JsonValueKind.Object)
					{
						continue;
					}
					string text2 = ((item10.TryGetProperty("color", out var value16) && value16.ValueKind == JsonValueKind.String) ? value16.GetString() : null);
					List<float> list5 = new List<float>();
					if (item10.TryGetProperty("points", out var value17) && value17.ValueKind == JsonValueKind.Array)
					{
						foreach (JsonElement item11 in value17.EnumerateArray())
						{
							if (item11.ValueKind == JsonValueKind.Number)
							{
								list5.Add(item11.GetSingle());
							}
						}
					}
					float num = ((item10.TryGetProperty("width", out var value18) && value18.ValueKind == JsonValueKind.Number) ? value18.GetSingle() : 0f);
					int order = ((item10.TryGetProperty("order", out var value19) && value19.ValueKind == JsonValueKind.Number) ? value19.GetInt32() : 0);
					bool flag = item10.TryGetProperty("filled", out var value20) && value20.ValueKind == JsonValueKind.True;
					bool flag2 = item10.TryGetProperty("triangles", out var value21) && value21.ValueKind == JsonValueKind.True;
					if (!string.IsNullOrEmpty(text2) && list5.Count >= 2 && (!(num <= 0f) || flag || flag2))
					{
						float? z2 = ((item10.TryGetProperty("z", out var value22) && value22.ValueKind == JsonValueKind.Number) ? new float?(value22.GetSingle()) : ((float?)null));
						float? alpha = ((item10.TryGetProperty("alpha", out var value23) && value23.ValueKind == JsonValueKind.Number) ? new float?(value23.GetSingle()) : ((float?)null));
						list2.Add(new MapCreatorStrokeDto(text2, num, item10.TryGetProperty("aboveLabels", out var value24) && value24.ValueKind == JsonValueKind.True, list5, flag, order, flag2, z2, alpha));
					}
				}
			}
		}
		return (Colours: dictionary, Sea: item, Name: item2, Photos: list, Strokes: list2, RemoveWater: item3, Relief: item4, LayerOrder: item5, LabelErase: list3);
	}

	private static GunSoundRefDto? ParseGunSoundRef(JsonElement obj, string propName)
	{
		if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(propName, out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		string text = Opt(value, "kind");
		string text2 = Opt(value, "id");
		if (!string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(text2))
		{
			return new GunSoundRefDto(text, text2);
		}
		return null;
	}

	private static Dictionary<string, GunSoundSelectionEntryDto> ParseGunSoundSelection(JsonElement obj, string propName)
	{
		Dictionary<string, GunSoundSelectionEntryDto> dictionary = new Dictionary<string, GunSoundSelectionEntryDto>(StringComparer.Ordinal);
		if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(propName, out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return dictionary;
		}
		foreach (JsonProperty item in value.EnumerateObject())
		{
			if (item.Value.ValueKind == JsonValueKind.Object)
			{
				GunSoundSelectionEntryDto gunSoundSelectionEntryDto = new GunSoundSelectionEntryDto(ParseGunSoundRef(item.Value, "normal"), ParseGunSoundRef(item.Value, "suppressed"), Opt(item.Value, "tail"), ParseGunSoundEdit(item.Value, "normalEdit"), ParseGunSoundEdit(item.Value, "suppressedEdit"), ParseGunSoundJson<GunSoundMixDto>(item.Value, "normalMix"), ParseGunSoundJson<GunSoundMixDto>(item.Value, "suppressedMix"), ParseGunSoundJson<GunSoundSuppressorDto>(item.Value, "suppressedAuto"));
				if ((object)gunSoundSelectionEntryDto.Normal != null || (object)gunSoundSelectionEntryDto.Suppressed != null)
				{
					dictionary[item.Name] = gunSoundSelectionEntryDto;
				}
			}
		}
		return dictionary;
	}

	private static GunSoundEditDto? ParseGunSoundEdit(JsonElement obj, string propName)
	{
		if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(propName, out var e) || e.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		GunSoundEditDto gunSoundEditDto = new GunSoundEditDto(N("volumeDb"), N("pitchSt"), N("lowDb"), N("midDb"), N("highDb"), N("lowCutHz"), N("highCutHz"), N("punch"), N("drive"), N("trimStartMs"), N("trimEndMs"), N("fadeInMs"), N("fadeOutMs"), N("comp"), N("room"), N("roomSize"));
		if (!(gunSoundEditDto == new GunSoundEditDto()))
		{
			return gunSoundEditDto;
		}
		return null;
		double N(string name)
		{
			if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var value2) || !double.IsFinite(value2))
			{
				return 0.0;
			}
			return value2;
		}
	}

	private static T? ParseGunSoundJson<T>(JsonElement obj, string propName) where T : class
	{
		if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(propName, out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		try
		{
			return JsonSerializer.Deserialize<T>(value.GetRawText(), GunSoundMixJson);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static Guid? ParseOptionalGuid(JsonElement? payload, string propName)
	{
		if (!payload.HasValue)
		{
			return null;
		}
		if (!payload.Value.TryGetProperty(propName, out var value))
		{
			return null;
		}
		if (value.ValueKind == JsonValueKind.Null)
		{
			return null;
		}
		string text = value.GetString();
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}
		if (!Guid.TryParse(text, out var result))
		{
			return null;
		}
		return result;
	}

	private static object? JsonElementToObject(JsonElement el)
	{
		switch (el.ValueKind)
		{
		case JsonValueKind.Undefined:
		case JsonValueKind.Null:
			return null;
		case JsonValueKind.True:
			return true;
		case JsonValueKind.False:
			return false;
		case JsonValueKind.String:
			return el.GetString();
		case JsonValueKind.Number:
		{
			if (el.TryGetInt64(out var value))
			{
				return value;
			}
			if (el.TryGetDouble(out var value2))
			{
				return value2;
			}
			return el.GetRawText();
		}
		case JsonValueKind.Object:
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object>();
			{
				foreach (JsonProperty item in el.EnumerateObject())
				{
					dictionary[item.Name] = JsonElementToObject(item.Value);
				}
				return dictionary;
			}
		}
		case JsonValueKind.Array:
		{
			List<object> list = new List<object>();
			{
				foreach (JsonElement item2 in el.EnumerateArray())
				{
					list.Add(JsonElementToObject(item2));
				}
				return list;
			}
		}
		default:
			return el.GetRawText();
		}
	}

	private void AddGameBackupHandlers(Dictionary<string, Func<JsonElement?, Task<object?>>> h)
	{
		IAppBridge bridge = _bridge;
		AppBridge b = bridge as AppBridge;
		if (b != null)
		{
			h["gameBackupStatus"] = async (JsonElement? _) => await b.GameBackupStatus();
			h["gameBackupMoveToGame"] = async (JsonElement? _) => await b.GameBackupMoveToGame();
			h["gameBackupReturnToData"] = async (JsonElement? _) => await b.GameBackupReturnToData();
		}
	}

	private void AddInteriorHandlers(Dictionary<string, Func<JsonElement?, Task<object?>>> h)
	{
		h["interiorsList"] = (JsonElement? _) => I(async (IInteriorsBridge b) => await b.InteriorsListAsync());
		h["interiorPrepare"] = (JsonElement? p) => I(async (IInteriorsBridge b) => await b.InteriorPrepareAsync(Need(p, "id")));
		h["interiorDraftGet"] = (JsonElement? p) => I(async (IInteriorsBridge b) => await b.InteriorDraftGetAsync(Need(p, "id")));
		h["interiorDraftSave"] = (JsonElement? p) => I(async (IInteriorsBridge b) => await b.InteriorDraftSaveAsync(Need(p, "id"), Need(p, "design")));
		h["interiorDraftDelete"] = (JsonElement? p) => I(async (IInteriorsBridge b) => await b.InteriorDraftDeleteAsync(Need(p, "id")));
		h["interiorApply"] = (JsonElement? p) => I(async (IInteriorsBridge b) => await b.InteriorApplyAsync(Need(p, "id"), Need(p, "design"), Opt(p, "name")));
		h["interiorRemove"] = (JsonElement? p) => I(async (IInteriorsBridge b) => await b.InteriorRemoveAsync(Need(p, "id")));
		h["interiorVanilla"] = (JsonElement? p) => I(async (IInteriorsBridge b) => await b.InteriorVanillaAsync(Need(p, "id")));
		Task<object?> I(Func<IInteriorsBridge, Task<object?>> f)
		{
			if (!(_bridge is IInteriorsBridge arg))
			{
				throw new NotSupportedException("interiors");
			}
			return f(arg);
		}
		static string Need(JsonElement? p, string name)
		{
			string text = Opt(p, name);
			if (text == null || text.Length <= 0)
			{
				throw new ArgumentException(name + " is required");
			}
			return text;
		}
	}

	private void AddStockResetHandlers(Dictionary<string, Func<JsonElement?, Task<object?>>> h)
	{
		IAppBridge bridge = _bridge;
		AppBridge b = bridge as AppBridge;
		if (b == null)
		{
			return;
		}
		h["stockResetState"] = async (JsonElement? _) => await b.StockResetState();
		h["stockResetScan"] = async (JsonElement? p) => await b.StockResetScan(Opt(p, "mode"));
		h["stockResetCancel"] = async (JsonElement? _) => await b.StockResetCancel();
		h["stockResetApply"] = async (JsonElement? p) => await b.StockResetApply(Paths(p));
		h["stockResetQuarantineRestore"] = async (JsonElement? p) => await b.StockResetQuarantineRestore(Id(p));
		h["stockResetQuarantinePurge"] = async (JsonElement? p) => await b.StockResetQuarantinePurge(Id(p));
		h["stockResetOpenVerify"] = async (JsonElement? _) => await b.StockResetOpenVerify();
		h["restorePointsState"] = async (JsonElement? _) => await b.RestorePointsState();
		h["restorePointsCreate"] = async (JsonElement? p) => await b.RestorePointsCreate(Opt(p, "label"));
		h["restorePointsCaptureNow"] = async (JsonElement? p) => await b.RestorePointsCaptureNow(Opt(p, "reason"));
		h["restorePointsRestore"] = async (JsonElement? p) => await b.RestorePointsRestore(Id(p));
		h["restorePointsDelete"] = async (JsonElement? p) => await b.RestorePointsDelete(Id(p));
		h["restorePointsPin"] = async (JsonElement? p) => await b.RestorePointsPin(Id(p), OptionalBool(p, "pinned") ?? true);
		h["restorePointsSetBudget"] = async (JsonElement? p) =>
		{
			if (!p.HasValue || !p.GetValueOrDefault().TryGetProperty("bytes", out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var value2))
			{
				throw new ArgumentException("bytes required");
			}
			long bytes = value2;
			return await b.RestorePointsSetBudget(bytes);
		};
		static string Id(JsonElement? payload)
		{
			return Opt(payload, "id") ?? throw new ArgumentException("id required");
		}
		static List<string> Paths(JsonElement? payload)
		{
			List<string> list = new List<string>();
			if (payload.HasValue && payload.GetValueOrDefault().TryGetProperty("paths", out var value) && value.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item in value.EnumerateArray())
				{
					if (item.ValueKind == JsonValueKind.String)
					{
						string text = item.GetString();
						if (text != null)
						{
							int length = text.Length;
							if (length > 0 && length <= 400)
							{
								list.Add(text);
							}
						}
					}
				}
			}
			return list;
		}
	}

	private void AddUpdateRpfCompactHandlers(Dictionary<string, Func<JsonElement?, Task<object?>>> h)
	{
		IAppBridge bridge = _bridge;
		AppBridge b = bridge as AppBridge;
		if (b != null)
		{
			h["updateRpfSpaceStatus"] = async (JsonElement? _) => await b.UpdateRpfSpaceStatus();
			h["updateRpfCompactNow"] = async (JsonElement? _) => await b.UpdateRpfCompactNow();
		}
	}
}
