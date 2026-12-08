using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MiamiGraphics.Bridge;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;
using MiamiGraphics.Core.Update;
using MiamiGraphics.Shell.Admin;
using MiamiGraphics.Shell.Bridge;
using MiamiGraphics.Shell.Repositories;
using MiamiGraphics.Shell.Repositories.Supabase;
using MiamiGraphics.Shell.Services;
using MiamiGraphics.Shell.Services.Recommendations;
using Microsoft.Web.WebView2.Core;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Shell;

public partial class MainWindow : Window, IComponentConnector
{
	private struct POINTSTRUCT
	{
		public int X;

		public int Y;
	}

	private struct MINMAXINFO
	{
		public POINTSTRUCT ptReserved;

		public POINTSTRUCT ptMaxSize;

		public POINTSTRUCT ptMaxPosition;

		public POINTSTRUCT ptMinTrackSize;

		public POINTSTRUCT ptMaxTrackSize;
	}

	private struct RECTSTRUCT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct MONITORINFO
	{
		public int cbSize;

		public RECTSTRUCT rcMonitor;

		public RECTSTRUCT rcWork;

		public int dwFlags;
	}

	private enum DwmWindowCornerPreference
	{
		Default,
		DoNotRound,
		Round,
		RoundSmall
	}

	private sealed class ArenaServeBurst
	{
		public int Count;

		public long Bytes;

		public double ReadMs;

		public double MaxTotalMs;

		public int MaxInFlight;

		public readonly List<double> Totals = new List<double>();

		public readonly Stopwatch Since = Stopwatch.StartNew();
	}

	private static readonly string[] BgGameProcessNames = new string[3] { "GTA5", "GTA5_Enhanced", "PlayGTAV" };

	private static readonly TimeSpan BgMemoryLowAfter = TimeSpan.FromMinutes(1.0);

	private DispatcherTimer? _bgTimer;

	private bool _bgHidden;

	private bool _bgLoweredPriority;

	private bool _bgMemoryLow;

	private DateTime _bgHiddenAt;

	private uint _bgLastPid;

	private bool _bgLastPidIsGame;

	private nint _bgGameHwnd;

	private const uint GW_HWNDPREV = 3u;

	private const string WebView2BootstrapperUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

	private const int WM_NCHITTEST = 132;

	private const int HTCAPTION = 2;

	private const double NativeTitlebarHeight = 36.0;

	private const double NativeTitlebarLeftSafeWidth = 245.0;

	private const double NativeTitlebarRightSafeWidth = 152.0;

	private WebViewBridgeHost? _bridgeHost;

	private LocalWebServer? _localWebServer;

	private GunsmithApiInterceptor? _gunsmithApi;

	private DispatcherTimer? _splashFallback;

	private AssetCache? _assetCache;

	private Task? _assetIndexWarm;

	private bool _splashHidden;

	private bool _webViewNavigated;

	private DateTime _splashShownAt = DateTime.UtcNow;

	private DateTime _splashNavigatedAt = DateTime.UtcNow;

	private const int MinSplashDurationMs = 1800;

	private const int FadeOutMs = 1100;

	private bool _bootOkWritten;

	private string? _partnerScriptId;

	private bool _partnerHooked;

	private static string _devBrowserArgs = "";

	private int _gpuProcessFailures;

	private AppBridge? _appBridge;

	private bool _fullscreen;

	private WindowState _preFullscreenState;

	private const int WM_GETMINMAXINFO = 36;

	private const int MONITOR_DEFAULTTONEAREST = 2;

	private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

	private bool _forceExitAllowed;

	private bool _showingInternalPage;

	private static bool _preferFixedWebView2Runtime;

	private static ProtectedExecDir.Hold? _webView2RuntimeHold;

	private static readonly object _webView2RuntimeHoldGate = new object();

	private static readonly HashSet<string> _verifiedWebView2Runtimes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static readonly TimeSpan WebView2BootstrapperWait = TimeSpan.FromMinutes(4.0);

	private static readonly TimeSpan WebView2MirrorWait = TimeSpan.FromMinutes(10.0);

	private const long WebView2MirrorZipMaxBytes = 734003200L;

	private const string WebView2MirrorZipSha256 = "";

	private int _arenaInFlight;

	private readonly object _arenaServeLock = new object();

	private ArenaServeBurst? _arenaBurst;

	private Timer? _arenaBurstTimer;

	private static string SoftwareRenderFlagPath => GpuAccelSettings.SoftwareFlagPath;

	private static string LocalWebView2RuntimeRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "WebView2Runtime");

	private void RegisterArmorInterceptor()
	{
		WebView.CoreWebView2.AddWebResourceRequestedFilter("https://armor.huntergraphics.local/*", CoreWebView2WebResourceContext.All);
		WebView.CoreWebView2.WebResourceRequested += (object? _, CoreWebView2WebResourceRequestedEventArgs args) =>
		{
			Uri uri;
			try
			{
				uri = new Uri(args.Request.Uri);
			}
			catch
			{
				return;
			}
			if (!string.Equals(uri.Host, "armor.huntergraphics.local", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			CoreWebView2Environment environment = WebView.CoreWebView2.Environment;
			try
			{
				string text = AppBridge.ResolveArmorServePath(uri.AbsolutePath);
				if (text == null || !File.Exists(text))
				{
					args.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", "Access-Control-Allow-Origin: *");
				}
				else
				{
					byte[] buffer = File.ReadAllBytes(text);
					args.Response = environment.CreateWebResourceResponse(new MemoryStream(buffer, writable: false), 200, "OK", "Content-Type: " + AppBridge.ArmorContentType(text) + "\r\nCache-Control: no-cache\r\nAccess-Control-Allow-Origin: *");
				}
			}
			catch (Exception)
			{
				try
				{
					args.Response = environment.CreateWebResourceResponse(null, 500, "Internal Server Error", "Access-Control-Allow-Origin: *");
				}
				catch
				{
				}
			}
		};
	}

	private void StartBackgroundWatch()
	{
		_bgTimer = new DispatcherTimer(DispatcherPriority.Background)
		{
			Interval = TimeSpan.FromSeconds(2.0)
		};
		_bgTimer.Tick += (object? _, EventArgs _) =>
		{
			UpdateBackgroundRender();
		};
		_bgTimer.Start();
		StateChanged += (object? _, EventArgs _) =>
		{
			UpdateBackgroundRender();
		};
		Activated += (object? _, EventArgs _) =>
		{
			UpdateBackgroundRender();
		};
		Deactivated += (object? _, EventArgs _) =>
		{
			UpdateBackgroundRender();
		};
		Closed += (object? _, EventArgs _) =>
		{
			_localWebServer?.Dispose();
			_bgTimer?.Stop();
		};
	}

	private void UpdateBackgroundRender()
	{
		UpdateBackgroundRenderCore();
		try
		{
			_appBridge?.NotifyWindowSleep(_bgHidden, IsActive);
		}
		catch
		{
		}
	}

	private void UpdateBackgroundRenderCore()
	{
		if (!_splashHidden)
		{
			return;
		}
		string why = "";
		bool flag;
		try
		{
			flag = ShouldHideUi(out why);
		}
		catch
		{
			flag = false;
		}
		bool flag2 = !UpdateRpfMutex.NoWriterInside;
		if (flag == _bgHidden)
		{
			if ((flag && _bgLoweredPriority) & flag2)
			{
				SetPriority(ProcessPriorityClass.BelowNormal, ProcessPriorityClass.Normal);
				_bgLoweredPriority = false;
			}
			if (flag && !_bgMemoryLow && DateTime.UtcNow - _bgHiddenAt >= BgMemoryLowAfter)
			{
				SetWebViewMemoryLow(low: true);
			}
			return;
		}
		_bgHidden = flag;
		if (flag)
		{
			_bgHiddenAt = DateTime.UtcNow;
			WebView.Visibility = Visibility.Hidden;
			_bgLoweredPriority = !flag2 && SetPriority(ProcessPriorityClass.Normal, ProcessPriorityClass.BelowNormal);
			SessionLog.Info("render", why + " - интерфейс не рисуется, приоритет ниже обычного");
			return;
		}
		WebView.Visibility = Visibility.Visible;
		SetWebViewMemoryLow(low: false);
		if (_bgLoweredPriority)
		{
			SetPriority(ProcessPriorityClass.BelowNormal, ProcessPriorityClass.Normal);
		}
		_bgLoweredPriority = false;
		if (IsActive)
		{
			WebView.Focus();
		}
		SessionLog.Info("render", $"окно снова на виду (в фоне {(DateTime.UtcNow - _bgHiddenAt).TotalMinutes:F0} мин)");
	}

	private bool ShouldHideUi(out string why)
	{
		why = "";
		if (WindowState == WindowState.Minimized)
		{
			why = "окно свёрнуто";
			return true;
		}
		if (IsActive)
		{
			return false;
		}
		nint foregroundWindow = GetForegroundWindow();
		if (foregroundWindow == IntPtr.Zero)
		{
			return false;
		}
		GetWindowThreadProcessId(foregroundWindow, out var processId);
		if (processId == 0 || processId == Environment.ProcessId)
		{
			return false;
		}
		if (processId != _bgLastPid)
		{
			_bgLastPid = processId;
			_bgLastPidIsGame = false;
			try
			{
				Process p = Process.GetProcessById((int)processId);
				try
				{
					_bgLastPidIsGame = Array.Exists(BgGameProcessNames, (string n) => n.Equals(p.ProcessName, StringComparison.OrdinalIgnoreCase));
				}
				finally
				{
					if (p != null)
					{
						((IDisposable)p).Dispose();
					}
				}
			}
			catch
			{
			}
		}
		nint handle = new WindowInteropHelper(this).Handle;
		if (_bgLastPidIsGame)
		{
			if (!GameCoversUs(foregroundWindow, handle))
			{
				_bgGameHwnd = IntPtr.Zero;
				return false;
			}
			_bgGameHwnd = foregroundWindow;
			why = "поверх окна игра";
			return true;
		}
		if (_bgHidden && _bgGameHwnd != IntPtr.Zero)
		{
			if (IsWindow(_bgGameHwnd) && IsWindowVisible(_bgGameHwnd) && !IsIconic(_bgGameHwnd) && GameCoversUs(_bgGameHwnd, handle) && IsAboveInZOrder(_bgGameHwnd, handle))
			{
				why = "поверх окна игра";
				return true;
			}
			_bgGameHwnd = IntPtr.Zero;
		}
		return false;
	}

	private static bool GameCoversUs(nint gameWnd, nint own)
	{
		nint num = MonitorFromWindow(own, 2);
		if (num == IntPtr.Zero || MonitorFromWindow(gameWnd, 2) != num)
		{
			return false;
		}
		if (!GetWindowRect(gameWnd, out var rect) || !GetWindowRect(own, out var rect2))
		{
			return false;
		}
		MONITORINFO lpmi = new MONITORINFO
		{
			cbSize = Marshal.SizeOf<MONITORINFO>()
		};
		if (!GetMonitorInfo(num, ref lpmi) || !Covers(rect, lpmi.rcMonitor))
		{
			return Covers(rect, rect2);
		}
		return true;
	}

	private static bool IsAboveInZOrder(nint above, nint below)
	{
		nint window = GetWindow(below, 3u);
		for (int i = 0; i < 4096; i++)
		{
			if (window == IntPtr.Zero)
			{
				break;
			}
			if (window == above)
			{
				return true;
			}
			window = GetWindow(window, 3u);
		}
		return false;
	}

	private static bool Covers(RECTSTRUCT outer, RECTSTRUCT inner)
	{
		if (outer.Left <= inner.Left && outer.Top <= inner.Top && outer.Right >= inner.Right)
		{
			return outer.Bottom >= inner.Bottom;
		}
		return false;
	}

	private static bool SetPriority(ProcessPriorityClass from, ProcessPriorityClass to)
	{
		try
		{
			using Process process = Process.GetCurrentProcess();
			if (process.PriorityClass != from)
			{
				return false;
			}
			process.PriorityClass = to;
			return true;
		}
		catch
		{
			return false;
		}
	}

	private void SetWebViewMemoryLow(bool low)
	{
		if (_bgMemoryLow == low)
		{
			return;
		}
		try
		{
			CoreWebView2 coreWebView = WebView.CoreWebView2;
			if (coreWebView != null)
			{
				coreWebView.MemoryUsageTargetLevel = (low ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal);
				_bgMemoryLow = low;
			}
		}
		catch
		{
		}
	}

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hWnd, out RECTSTRUCT rect);

	[DllImport("user32.dll")]
	private static extern nint GetWindow(nint hWnd, uint cmd);

	[DllImport("user32.dll")]
	private static extern bool IsWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint hWnd);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(nint hWnd);

	private void RegisterBridgeResourcesInterceptor()
	{
		WebView.CoreWebView2.AddWebResourceRequestedFilter("https://res.huntergraphics.local/*", CoreWebView2WebResourceContext.All);
		AppDomain.CurrentDomain.ProcessExit += (object? _, EventArgs _) =>
		{
			BridgeResources.Shutdown();
		};
		WebView.CoreWebView2.WebResourceRequested += async (object? _, CoreWebView2WebResourceRequestedEventArgs args) =>
		{
			Uri uri;
			try
			{
				uri = new Uri(args.Request.Uri);
			}
			catch
			{
				return;
			}
			if (!string.Equals(uri.Host, "res.huntergraphics.local", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			CoreWebView2Environment env = WebView.CoreWebView2.Environment;
			string text = args.Request.Method?.ToUpperInvariant() ?? "GET";
			CoreWebView2Deferral deferral = args.GetDeferral();
			try
			{
				if ((text == "POST" || text == "OPTIONS") ? true : false)
				{
					string text2 = HeaderOrNull(args.Request.Headers, "Origin");
					if (text2 == null || !Uri.TryCreate(text2, UriKind.Absolute, out Uri result) || !WebViewBridgeHost.IsAppOrigin(result) || !string.Equals(uri.AbsolutePath, "/upload", StringComparison.Ordinal))
					{
						args.Response = env.CreateWebResourceResponse(null, 403, "Forbidden", "");
					}
					else
					{
						string cors = "Access-Control-Allow-Origin: " + text2 + "\r\nVary: Origin";
						if (text == "OPTIONS")
						{
							args.Response = env.CreateWebResourceResponse(null, 204, "No Content", cors + "\r\nAccess-Control-Allow-Methods: POST\r\nAccess-Control-Allow-Headers: Content-Type\r\nAccess-Control-Max-Age: 600");
						}
						else
						{
							string type = HttpUtility.ParseQueryString(uri.Query)["type"];
							byte[] body = null;
							Stream content = args.Request.Content;
							if (content != null)
							{
								using MemoryStream memoryStream = new MemoryStream();
								content.CopyTo(memoryStream);
								if (memoryStream.Length > 0 && memoryStream.Length <= 268435456)
								{
									body = memoryStream.ToArray();
								}
							}
							if (body == null)
							{
								args.Response = env.CreateWebResourceResponse(null, 413, "Payload Too Large", cors);
							}
							else
							{
								byte[] buffer = JsonSerializer.SerializeToUtf8Bytes(new
								{
									url = await Task.Run(() => BridgeResources.Put(body, type ?? "application/octet-stream"))
								});
								args.Response = env.CreateWebResourceResponse(new MemoryStream(buffer, writable: false), 200, "OK", "Content-Type: application/json\r\nCache-Control: no-store\r\n" + cors);
							}
						}
					}
				}
				else
				{
					string path = uri.AbsolutePath;
					(byte[], string, bool) tuple = await Task.Run(() => ((byte[] data, string mime, bool immutable))((!BridgeResources.TryServe(path, out byte[] data, out string mime, out bool immutable)) ? default((byte[], string, bool)) : (data: data, mime: mime, immutable: immutable)));
					if (tuple.Item1 == null)
					{
						args.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "Access-Control-Allow-Origin: *");
					}
					else
					{
						args.Response = env.CreateWebResourceResponse(new MemoryStream(tuple.Item1, writable: false), 200, "OK", $"Content-Type: {tuple.Item2}\r\nContent-Length: {tuple.Item1.Length}\r\nCache-Control: {(tuple.Item3 ? "max-age=31536000, immutable" : "no-cache")}\r\n" + "Access-Control-Allow-Origin: *");
					}
				}
			}
			catch (Exception)
			{
				try
				{
					args.Response = env.CreateWebResourceResponse(null, 500, "Internal Server Error", "Access-Control-Allow-Origin: *");
				}
				catch
				{
				}
			}
			finally
			{
				deferral.Complete();
			}
		};
	}

	private static string? HeaderOrNull(CoreWebView2HttpRequestHeaders headers, string name)
	{
		try
		{
			return headers.Contains(name) ? headers.GetHeader(name) : null;
		}
		catch
		{
			return null;
		}
	}

	private void RegisterClothingInterceptor()
	{
		WebView.CoreWebView2.AddWebResourceRequestedFilter("https://clothing.huntergraphics.local/*", CoreWebView2WebResourceContext.All);
		WebView.CoreWebView2.WebResourceRequested += async (object? _, CoreWebView2WebResourceRequestedEventArgs args) =>
		{
			Uri uri;
			try
			{
				uri = new Uri(args.Request.Uri);
			}
			catch
			{
				return;
			}
			if (!string.Equals(uri.Host, "clothing.huntergraphics.local", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			CoreWebView2Environment env = WebView.CoreWebView2.Environment;
			CoreWebView2Deferral deferral = args.GetDeferral();
			try
			{
				(byte[], string)? tuple = ((_appBridge != null) ? (await _appBridge.ClothingServeAsync(uri.AbsolutePath)) : (((byte[], string)?)null));
				(byte[], string)? tuple2 = tuple;
				if (tuple2.HasValue)
				{
					(byte[], string) valueOrDefault = tuple2.GetValueOrDefault();
					string absolutePath = uri.AbsolutePath;
					string value = ((absolutePath.StartsWith("/preview/") || absolutePath.StartsWith("/wiki/") || absolutePath.StartsWith("/anim/thumb/") || absolutePath.StartsWith("/anim/video/") || absolutePath.StartsWith("/overlay/thumb/")) ? "max-age=31536000, immutable" : "no-cache");
					string text = $"Content-Type: {valueOrDefault.Item2}\r\nCache-Control: {value}\r\n{"Access-Control-Allow-Origin: *"}";
					if (valueOrDefault.Item2.StartsWith("video/"))
					{
						(int, int)? tuple3 = ClothingRange(args.Request, valueOrDefault.Item1.Length);
						if (tuple3.HasValue)
						{
							(int, int) valueOrDefault2 = tuple3.GetValueOrDefault();
							args.Response = env.CreateWebResourceResponse(new MemoryStream(valueOrDefault.Item1, valueOrDefault2.Item1, valueOrDefault2.Item2, writable: false), 206, "Partial Content", $"{text}\r\nAccept-Ranges: bytes\r\nContent-Range: bytes {valueOrDefault2.Item1}-{valueOrDefault2.Item1 + valueOrDefault2.Item2 - 1}/{valueOrDefault.Item1.Length}");
							return;
						}
					}
					args.Response = env.CreateWebResourceResponse(new MemoryStream(valueOrDefault.Item1, writable: false), 200, "OK", valueOrDefault.Item2.StartsWith("video/") ? (text + "\r\nAccept-Ranges: bytes") : text);
				}
				else
				{
					args.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "Access-Control-Allow-Origin: *");
				}
			}
			catch (Exception)
			{
				try
				{
					args.Response = env.CreateWebResourceResponse(null, 500, "Internal Server Error", "Access-Control-Allow-Origin: *");
				}
				catch
				{
				}
			}
			finally
			{
				deferral.Complete();
			}
		};
	}

	private static (int From, int Length)? ClothingRange(CoreWebView2WebResourceRequest req, int size)
	{
		if (size == 0 || !req.Headers.Contains("Range"))
		{
			return null;
		}
		Match match = Regex.Match(req.Headers.GetHeader("Range").Trim(), "^bytes=(\\d*)-(\\d*)$");
		if (!match.Success || (match.Groups[1].Length == 0 && match.Groups[2].Length == 0))
		{
			return null;
		}
		long num = size - 1;
		long result;
		if (match.Groups[1].Length == 0)
		{
			result = (long.TryParse(match.Groups[2].Value, out var result2) ? Math.Max(0L, size - result2) : 0);
		}
		else
		{
			if (!long.TryParse(match.Groups[1].Value, out result) || result >= size)
			{
				return null;
			}
			if (match.Groups[2].Length > 0 && long.TryParse(match.Groups[2].Value, out var result3))
			{
				num = Math.Min(result3, size - 1);
			}
		}
		if (num >= result)
		{
			return ((int)result, (int)(num - result + 1));
		}
		return null;
	}

	private void RegisterVegetationInterceptor()
	{
		WebView.CoreWebView2.AddWebResourceRequestedFilter("https://veg.huntergraphics.local/*", CoreWebView2WebResourceContext.All);
		WebView.CoreWebView2.WebResourceRequested += (object? _, CoreWebView2WebResourceRequestedEventArgs args) =>
		{
			Uri uri;
			try
			{
				uri = new Uri(args.Request.Uri);
			}
			catch
			{
				return;
			}
			if (!string.Equals(uri.Host, "veg.huntergraphics.local", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			CoreWebView2Environment environment = WebView.CoreWebView2.Environment;
			try
			{
				string text = AppBridge.ResolveVegetationServePath(uri.AbsolutePath);
				if (text == null || !File.Exists(text))
				{
					args.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", "Access-Control-Allow-Origin: *");
				}
				else
				{
					byte[] buffer = File.ReadAllBytes(text);
					args.Response = environment.CreateWebResourceResponse(new MemoryStream(buffer, writable: false), 200, "OK", "Content-Type: " + AppBridge.VegetationContentType(text) + "\r\nCache-Control: max-age=31536000, immutable\r\nAccess-Control-Allow-Origin: *");
				}
			}
			catch (Exception)
			{
				try
				{
					args.Response = environment.CreateWebResourceResponse(null, 500, "Internal Server Error", "Access-Control-Allow-Origin: *");
				}
				catch
				{
				}
			}
		};
	}

	private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
	{
		string a = null;
		try
		{
			a = e.TryGetWebMessageAsString();
		}
		catch
		{
		}
		if (string.Equals(a, "app-ready", StringComparison.Ordinal))
		{
			RequestHideSplashOverlay();
			WriteBootOkOnce();
		}
	}

	private void WriteBootOkOnce()
	{
		if (!_bootOkWritten)
		{
			_bootOkWritten = true;
			Assembly executingAssembly = Assembly.GetExecutingAssembly();
			string version = (executingAssembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), inherit: false).OfType<AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? executingAssembly.GetName().Version?.ToString(3) ?? "").Split('+')[0];
			Task.Run(() =>
			{
				BootTrial.WriteBootOk(version);
			});
		}
	}

	private void RequestHideSplashOverlay()
	{
		if (_splashHidden)
		{
			return;
		}
		double totalMilliseconds = (DateTime.UtcNow - _splashShownAt).TotalMilliseconds;
		if (totalMilliseconds >= 1800.0)
		{
			HideSplashOverlay();
			return;
		}
		int num = (int)(1800.0 - totalMilliseconds);
		DispatcherTimer holdTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(num)
		};
		holdTimer.Tick += (object? _, EventArgs _) =>
		{
			holdTimer.Stop();
			HideSplashOverlay();
		};
		holdTimer.Start();
	}

	private void HideSplashOverlay()
	{
		if (_splashHidden)
		{
			return;
		}
		_splashHidden = true;
		_splashFallback?.Stop();
		if (SplashOverlay == null)
		{
			return;
		}
		DoubleAnimation doubleAnimation = new DoubleAnimation
		{
			From = SplashOverlay.Opacity,
			To = 0.0,
			Duration = TimeSpan.FromMilliseconds(1100.0),
			EasingFunction = new CubicEase
			{
				EasingMode = EasingMode.EaseInOut
			}
		};
		doubleAnimation.Completed += (object? _, EventArgs _) =>
		{
			if (SplashOverlay != null)
			{
				SplashOverlay.Visibility = Visibility.Collapsed;
			}
		};
		SplashOverlay.BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
	}

	public MainWindow()
	{
		SessionLog.Info("startup", "creating main window");
		ConfigureWebViewUserDataFolder();
		InitializeComponent();
		SessionLog.Info("startup", "main window initialized");
		if (PartnerPrefs.NovaHidden)
		{
			SplashCross.Visibility = Visibility.Collapsed;
			SplashNova.Visibility = Visibility.Collapsed;
		}
		PreviewKeyDown += BlockBrowserInspectionKeys;
		StartBackgroundWatch();
		try
		{
			Assembly executingAssembly = Assembly.GetExecutingAssembly();
			string text = executingAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
			string text2 = ((!string.IsNullOrWhiteSpace(text)) ? text.Split('+')[0] : executingAssembly.GetName().Version?.ToString(3));
			if (!string.IsNullOrWhiteSpace(text2))
			{
				SplashVersion.Text = "MIAMI GRAPHICS  |  V" + text2;
			}
		}
		catch
		{
		}
	}

	private void SetSplashStatus(string text)
	{
		try
		{
			Dispatcher.Invoke(() =>
			{
				if (!_splashHidden && SplashStatus != null)
				{
					SplashStatus.Text = text;
				}
			});
		}
		catch
		{
		}
	}

	private async Task RegisterPartnerScriptAsync()
	{
		try
		{
			CoreWebView2 coreWebView = WebView.CoreWebView2;
			if (coreWebView == null)
			{
				return;
			}
			if (_partnerScriptId != null)
			{
				coreWebView.RemoveScriptToExecuteOnDocumentCreated(_partnerScriptId);
			}
			_partnerScriptId = await coreWebView.AddScriptToExecuteOnDocumentCreatedAsync(PartnerPrefs.PageScript(PartnerPrefs.NovaHidden));
		}
		catch (Exception ex)
		{
			SessionLog.Warn("partner", "page script failed: " + ex.Message);
		}
		if (_partnerHooked)
		{
			return;
		}
		_partnerHooked = true;
		PartnerPrefs.Changed += (bool hidden) =>
		{
			Dispatcher.InvokeAsync(() => RegisterPartnerScriptAsync());
		};
	}

	private static void ConfigureWebViewUserDataFolder()
	{
		ScrubWebView2EnvironmentOverrides();
		string webViewUserDataFolder = GetWebViewUserDataFolder();
		Directory.CreateDirectory(webViewUserDataFolder);
		Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", webViewUserDataFolder);
	}

	private static void ScrubWebView2EnvironmentOverrides()
	{
		IDictionary environmentVariables;
		try
		{
			environmentVariables = Environment.GetEnvironmentVariables();
		}
		catch
		{
			return;
		}
		foreach (DictionaryEntry item in environmentVariables)
		{
			if (item.Key is string text && text.StartsWith("WEBVIEW2_", StringComparison.OrdinalIgnoreCase))
			{
				if (DevMode.Enabled && text.Equals("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", StringComparison.OrdinalIgnoreCase))
				{
					_devBrowserArgs = FilterDevBrowserArgs(item.Value as string);
				}
				try
				{
					Environment.SetEnvironmentVariable(text, null);
					SessionLog.Warn("wv2", "переменная " + text + " из окружения пользователя проигнорирована");
				}
				catch
				{
				}
			}
		}
	}

	private static string FilterDevBrowserArgs(string? raw)
	{
		if (string.IsNullOrWhiteSpace(raw))
		{
			return "";
		}
		List<string> list = new List<string>();
		string[] array = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		foreach (string text in array)
		{
			if (Regex.IsMatch(text, "\\A--remote-debugging-port=\\d{1,5}\\z"))
			{
				list.Add(text);
			}
			else
			{
				SessionLog.Warn("wv2", "DEV: аргумент Chromium «" + text + "» не из белого списка - пропущен");
			}
		}
		return string.Join(' ', list);
	}

	private static string GetWebViewUserDataFolder()
	{
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "WebView2");
	}

	public void SetFullscreen(bool on)
	{
		if (_fullscreen != on)
		{
			if (on)
			{
				_preFullscreenState = WindowState;
			}
			_fullscreen = on;
			WindowState = (on ? WindowState.Maximized : _preFullscreenState);
		}
	}

	private void Window_StateChanged(object? sender, EventArgs e)
	{
		try
		{
			_appBridge?.NotifyWindowState(WindowState == WindowState.Maximized);
		}
		catch
		{
		}
	}

	private void Window_SourceInitialized(object? sender, EventArgs e)
	{
		try
		{
			nint handle = new WindowInteropHelper(this).Handle;
			int attrValue = 2;
			DwmSetWindowAttribute(handle, 33, ref attrValue, 4);
			if (PresentationSource.FromVisual(this) is HwndSource hwndSource)
			{
				hwndSource.AddHook(WndProc);
			}
		}
		catch
		{
		}
	}

	private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		switch (msg)
		{
		case 36:
			try
			{
				nint num = MonitorFromWindow(hwnd, 2);
				if (num != IntPtr.Zero)
				{
					MONITORINFO lpmi = new MONITORINFO
					{
						cbSize = Marshal.SizeOf<MONITORINFO>()
					};
					if (GetMonitorInfo(num, ref lpmi))
					{
						RECTSTRUCT rcWork = lpmi.rcWork;
						MINMAXINFO structure = Marshal.PtrToStructure<MINMAXINFO>(lParam);
						structure.ptMaxPosition.X = rcWork.Left - lpmi.rcMonitor.Left;
						structure.ptMaxPosition.Y = rcWork.Top - lpmi.rcMonitor.Top;
						structure.ptMaxSize.X = rcWork.Right - rcWork.Left;
						structure.ptMaxSize.Y = rcWork.Bottom - rcWork.Top;
						double num2 = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
						structure.ptMinTrackSize.X = (int)(MinWidth * num2);
						structure.ptMinTrackSize.Y = (int)(MinHeight * num2);
						Marshal.StructureToPtr(structure, lParam, fDeleteOld: false);
						handled = true;
					}
				}
			}
			catch
			{
			}
			return IntPtr.Zero;
		default:
			return IntPtr.Zero;
		case 132:
		{
			Point screenPointFromLParam = GetScreenPointFromLParam(lParam);
			Point point = PointFromScreen(screenPointFromLParam);
			// Reserve a usable resize area before handling the custom title bar.
			if (!_fullscreen && WindowState == WindowState.Normal && point.X >= 0 && point.Y >= 0 && point.X < ActualWidth && point.Y < ActualHeight)
			{
				const double border = 10.0;
				bool left = point.X < border;
				bool right = point.X >= ActualWidth - border;
				bool top = point.Y < border;
				bool bottom = point.Y >= ActualHeight - border;
				int hit = top ? (left ? 13 : right ? 14 : 12) : bottom ? (left ? 16 : right ? 17 : 15) : left ? 10 : right ? 11 : 0;
				if (hit != 0)
				{
					handled = true;
					return new IntPtr(hit);
				}
			}
			if (point.Y >= 0.0 && point.Y < 36.0 && point.X >= 245.0 && point.X <= ActualWidth - 152.0)
			{
				handled = true;
				return new IntPtr(2);
			}
			return IntPtr.Zero;
		}
		}
	}

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hwnd, int flags);

	[DllImport("user32.dll")]
	private static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO lpmi);

	private static Point GetScreenPointFromLParam(nint lParam)
	{
		long num = ((IntPtr)lParam).ToInt64();
		short num2 = (short)(num & 0xFFFF);
		short num3 = (short)((num >> 16) & 0xFFFF);
		return new Point(num2, num3);
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

	public void RequestForceExit()
	{
		_forceExitAllowed = true;
		Dispatcher.Invoke(Close);
	}

	protected override void OnClosing(CancelEventArgs e)
	{
		if (!_forceExitAllowed && CriticalOperationGuard.IsActive)
		{
			e.Cancel = true;
			try
			{
				WebView?.CoreWebView2?.PostWebMessageAsJson("{\"kind\":\"event\",\"name\":\"app:criticalOpExitBlocked\",\"data\":null}");
				return;
			}
			catch (Exception)
			{
				MessageBox.Show(Loc.T("dialog.closeBlockedCriticalOp"), "Miami Graphics", MessageBoxButton.OK, MessageBoxImage.Exclamation);
				return;
			}
		}
		base.OnClosing(e);
		if (!e.Cancel)
		{
			RecEventQueue.Current?.FlushOnExit(TimeSpan.FromSeconds(2.0));
		}
	}

	private async void Window_Loaded(object sender, RoutedEventArgs e)
	{
		try
		{
			Rect workArea = SystemParameters.WorkArea;
			bool flag = false;
			if (Width > workArea.Width)
			{
				Width = Math.Max(MinWidth, Math.Floor(workArea.Width * 0.97));
				flag = true;
			}
			if (Height > workArea.Height)
			{
				Height = Math.Max(MinHeight, Math.Floor(workArea.Height * 0.95));
				flag = true;
			}
			if (flag)
			{
				Left = workArea.Left + Math.Max(0.0, (workArea.Width - Width) / 2.0);
				Top = workArea.Top + Math.Max(0.0, (workArea.Height - Height) / 2.0);
			}
		}
		catch
		{
		}
		await Dispatcher.Yield(DispatcherPriority.Background);
		SetSplashStatus(Loc.T("progress.splash.checkingComponents"));
		StringBuilder keyLog = new StringBuilder();
		var componentPreparation = Task.Run(async () =>
		{
			var timer = System.Diagnostics.Stopwatch.StartNew();

			await AdditionalsBootstrapper.EnsureAsync();
			try
			{
				string text = AdditionalsResolver.FindAdditionalsRoot();
				string text2 = ((text == null) ? null : Path.Combine(text, "keys"));
				StringBuilder stringBuilder = keyLog;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(16, 1, stringBuilder);
				handler.AppendLiteral("additionalsRoot=");
				handler.AppendFormatted(text ?? "<null>");
				stringBuilder2.AppendLine(ref handler);
				stringBuilder = keyLog;
				StringBuilder stringBuilder3 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder);
				handler.AppendLiteral("keysDir=");
				handler.AppendFormatted(text2 ?? "<null>");
				stringBuilder3.AppendLine(ref handler);
				if (text2 != null)
				{
					string[] array = new string[5] { "gtav_aes_key.dat", "gtav_hash_lut.dat", "gtav_ng_key.dat", "gtav_ng_decrypt_tables.dat", "gtav_ng_encrypt_luts.dat" };
					foreach (string text3 in array)
					{
						string text4 = Path.Combine(text2, text3);
						stringBuilder = keyLog;
						StringBuilder stringBuilder4 = stringBuilder;
						handler = new StringBuilder.AppendInterpolatedStringHandler(17, 3, stringBuilder);
						handler.AppendLiteral("  ");
						handler.AppendFormatted(text3);
						handler.AppendLiteral(": exists=");
						handler.AppendFormatted(File.Exists(text4));
						handler.AppendLiteral(" size=");
						handler.AppendFormatted(File.Exists(text4) ? new FileInfo(text4).Length : (-1));
						stringBuilder4.AppendLine(ref handler);
					}
				}
				bool loaded = text2 != null && File.Exists(Path.Combine(text2, "gtav_ng_key.dat")) && TryLoad(text2, "installed");
				if (!loaded)
				{
					keyLog.AppendLine("installed keys did not load - forcing fresh additionals download…");
					string text5 = await AdditionalsBootstrapper.ForceRefreshKeysAsync();
					stringBuilder = keyLog;
					StringBuilder stringBuilder5 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(24, 1, stringBuilder);
					handler.AppendLiteral("ForceRefreshKeysAsync → ");
					handler.AppendFormatted(text5 ?? "<null/failed>");
					stringBuilder5.AppendLine(ref handler);
					if (text5 != null)
					{
						loaded = TryLoad(text5, "refreshed");
					}
				}
				stringBuilder = keyLog;
				StringBuilder stringBuilder6 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(17, 1, stringBuilder);
				handler.AppendLiteral("FINAL keysLoaded=");
				handler.AppendFormatted(loaded);
				stringBuilder6.AppendLine(ref handler);
			}
			catch (Exception value)
			{
				StringBuilder stringBuilder = keyLog;
				StringBuilder stringBuilder8 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(22, 1, stringBuilder);
				handler.AppendLiteral("[Keys] outer failure: ");
				handler.AppendFormatted(value);
				stringBuilder8.AppendLine(ref handler);
			}
			finally
			{
				try
				{
					string path2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "keydiag.log");
					Directory.CreateDirectory(Path.GetDirectoryName(path2));
					File.WriteAllText(path2, $"[{DateTime.Now:u}]\n{keyLog}");
				}
				catch
				{
				}
			}
			SessionLog.Info("startup", $"component preparation: {timer.ElapsedMilliseconds} ms");
		});

		_assetCache = new AssetCache();
		AssetCache assetCache = _assetCache;
		_assetIndexWarm = Task.Run(() =>
		{
			assetCache.WarmInMemoryIndex();
		});
		MirrorSelector.ProbeHttpClientFactory = (TimeSpan timeout) => HttpClientFactory.CreateFragmenting(timeout);
		RegionAutoDetect.ApplyAtStartup();
		MirrorSelector.RuStorageProvider = () => ServerRegionStore.EffectiveRegion() == ServerRegion.Ru || DownloadSourceStore.Effective() == DownloadSource.Ru2;
		MirrorSelector.RuStoragePreference = DownloadSourceStore.RuStorage;
		try
		{
			MirrorSelector.RuStorageSeed = DeviceIdService.GetOrCreate();
		}
		catch
		{
		}
		MirrorSelector.RuStorageAutoShareFv = DownloadSourceStore.LoadRuShareFv();
		MirrorSelector.LogSink = (string line) =>
		{
			DownloadLog.Write("probe", line);
		};
		MirrorSelector.Warmup();
		try
		{
			await InitializeWebView2Async();
		}
		catch (Exception ex)
		{
			SessionLog.Error("wv2", "initial startup failed", ex);
			SetSplashStatus(Loc.T("progress.splash.repairingWebView2"));
			if (!(await TryRepairWebView2RuntimeAsync(ex, SetSplashStatus)))
			{
				MessageBox.Show(Loc.T("dialog.webView2StartFailedReinstall", ("error", ex.Message)), "Miami Graphics", MessageBoxButton.OK, MessageBoxImage.Hand);
				Close();
				return;
			}
			try
			{
				await InitializeWebView2Async();
				SetSplashStatus("");
			}
			catch (Exception ex2)
			{
				SessionLog.Error("wv2", "retry after repair failed", ex2);
				MessageBox.Show(Loc.T("dialog.webView2StartFailedRunAsAdmin", ("error", ex2.Message)), "Miami Graphics", MessageBoxButton.OK, MessageBoxImage.Hand);
				Close();
				return;
			}
		}
		WebView.CoreWebView2.ProcessFailed += (object? _, CoreWebView2ProcessFailedEventArgs pf) =>
		{
			SessionLog.Error("wv2", $"ProcessFailed kind={pf.ProcessFailedKind} reason={pf.Reason} exit={pf.ExitCode}");
			if (pf.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited || pf.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
			{
				try
				{
					Dispatcher.Invoke(() =>
					{
						try
						{
							WebView.CoreWebView2.Reload();
						}
						catch
						{
						}
					});
				}
				catch
				{
				}
			}
			if (pf.ProcessFailedKind == CoreWebView2ProcessFailedKind.GpuProcessExited)
			{
				int num = Interlocked.Increment(ref _gpuProcessFailures);
				if (num < 3)
				{
					try
					{
						Dispatcher.Invoke(() =>
						{
							GpuAccelSettings.RearmAfterGpuCrash(WebView.CoreWebView2.Environment);
						});
					}
					catch
					{
					}
				}
				if (num == 3)
				{
					SessionLog.Error("wv2", "GPU process died 3 times this session - flagging software rendering for next start");
					try
					{
						Directory.CreateDirectory(Path.GetDirectoryName(SoftwareRenderFlagPath));
						File.WriteAllText(SoftwareRenderFlagPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} gpu process exited x{num}");
					}
					catch (Exception ex14)
					{
						SessionLog.Error("wv2", "software flag write failed", ex14);
					}
					try
					{
						Dispatcher.Invoke(() =>
						{
							try
							{
								WebView.CoreWebView2.Reload();
							}
							catch
							{
							}
						});
					}
					catch
					{
					}
				}
			}
		};
		WebView.CoreWebView2.NavigationCompleted += (object? _, CoreWebView2NavigationCompletedEventArgs _) =>
		{
			_webViewNavigated = true;
		};
		WebView.CoreWebView2.NewWindowRequested += (object? _, CoreWebView2NewWindowRequestedEventArgs args) =>
		{
			args.Handled = true;
			if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out Uri result) || (result.Scheme != Uri.UriSchemeHttps && result.Scheme != Uri.UriSchemeHttp))
			{
				SessionLog.Warn("wv2", "window.open blocked: " + ClipForLog(args.Uri));
			}
			else
			{
				WebViewBridgeHost.TryOpenExternalUrl(result.AbsoluteUri, "window.open");
			}
		};
		WebView.CoreWebView2.NavigationStarting += OnMainFrameNavigationStarting;
		try
		{
			WebView.CoreWebView2.LaunchingExternalUriScheme += (object? _, CoreWebView2LaunchingExternalUriSchemeEventArgs args) =>
			{
				args.Cancel = true;
				SessionLog.Warn("wv2", "внешний протокол заблокирован: " + ClipForLog(args.Uri));
			};
		}
		catch (Exception ex3)
		{
			SessionLog.Warn("wv2", "LaunchingExternalUriScheme недоступен в этом рантайме (" + ex3.GetType().Name + ") - внешние протоколы из iframe не перехватываются");
		}
		await componentPreparation;
		SetSplashStatus("");
		SupabaseClient supabase = new SupabaseClient();
		string orCreate = DeviceIdService.GetOrCreate();
		IAppSettingsRepository settingsRepo = new SupabaseAppSettingsRepository(supabase, orCreate);
		IUserRepository userRepo = new SupabaseUserRepository(supabase);
		IReduxReviewsRepository reviewsRepo = new SupabaseReduxReviewsRepository(supabase);
		IUserBuildReviewsRepository buildReviewsRepo = new SupabaseUserBuildReviewsRepository(supabase);
		IInstallHistoryRepository installsRepo = new SupabaseInstallHistoryRepository(supabase);
		IHntCodesRepository hntCodesRepo = new SupabaseHntCodesRepository(supabase);
		AdminConfigService adminConfig = new AdminConfigService();
		AdminConfig adminConfig2 = await adminConfig.GetAsync();
		string? root = (string.IsNullOrWhiteSpace(adminConfig2.CleanUpdateRpfPath) ? string.Empty : (Path.GetDirectoryName(adminConfig2.CleanUpdateRpfPath) ?? string.Empty));
		GtaVersionsRegistry registry = new GtaVersionsRegistry();
		LocalFolderBackupSource fallback = new LocalFolderBackupSource(root);
		SupabaseBackupSource source = new SupabaseBackupSource(supabase, fallback);
		BackupService backupService = new BackupService(registry, source);
		IRemoteStorage remoteStorage = new UnconfiguredRemoteStorage();
		SupabaseReduxCatalogRepository catalog = new SupabaseReduxCatalogRepository(supabase, adminConfig);
		SupabaseReduxVersionsRepository versionsRepo = new SupabaseReduxVersionsRepository(supabase, adminConfig);
		SupabaseFeaturedPicksRepository featuredRepo = new SupabaseFeaturedPicksRepository(supabase, adminConfig);
		SupabaseGunpackRepository supabaseGunpackRepository = new SupabaseGunpackRepository(supabase);
		SupabaseGunpackWhitelistRepository supabaseGunpackWhitelistRepository = new SupabaseGunpackWhitelistRepository(supabase);
		IAdminGunpackQueueService gunpackQueue = null;
		PackZipCache packZipCache = new PackZipCache();
		HardwareLocator hardwareLocator = new HardwareLocator();
		Func<Task<string>> resolveGtaPath = async () =>
		{
			AdminConfig adminConfig3 = await adminConfig.GetAsync();
			return (!string.IsNullOrWhiteSpace(adminConfig3.GtaPathOverride) && Directory.Exists(adminConfig3.GtaPathOverride)) ? adminConfig3.GtaPathOverride : (await Task.Run(() => hardwareLocator.FindGtaPath() ?? string.Empty));
		};
		SelectedGunsInstaller selectedGunsInstaller = new SelectedGunsInstaller(supabaseGunpackRepository, supabaseGunpackWhitelistRepository, adminConfig, packZipCache, resolveGtaPath, supabase);
		GunpackInstaller gunpackInstaller = new GunpackInstaller(supabaseGunpackRepository, remoteStorage, adminConfig, supabase, selectedGunsInstaller);
		IAdminQueueService queue = null;
		SupabaseGtaPresetsRepository gtaPresetsRepo = new SupabaseGtaPresetsRepository(supabase, adminConfig);
		SupabaseUserBuildsRepository userBuildsRepo = new SupabaseUserBuildsRepository(supabase);
		AppBridge bridge = new AppBridge(settingsRepo, userRepo, backupService, adminConfig, remoteStorage, catalog, queue, supabase, reviewsRepo, installsRepo, versionsRepo, featuredRepo, supabaseGunpackRepository, supabaseGunpackWhitelistRepository, gunpackQueue, gunpackInstaller, selectedGunsInstaller, hntCodesRepo, gtaPresetsRepo, userBuildsRepo, buildReviewsRepo);
		bridge.AttachAssetCache(_assetCache);
		_appBridge = bridge;
		_bridgeHost = new WebViewBridgeHost(WebView.CoreWebView2, bridge);
		if (Environment.GetCommandLineArgs().Any(arg => string.Equals(arg, "--web", StringComparison.OrdinalIgnoreCase)))
		{
			try
			{
				_localWebServer = new LocalWebServer(_bridgeHost, Path.Combine(AppContext.BaseDirectory, "ui"));
				_localWebServer.Start();
				Process.Start(new ProcessStartInfo { FileName = _localWebServer.Url, UseShellExecute = true });
			}
			catch (Exception ex)
			{
				_localWebServer?.Dispose();
				_localWebServer = null;
				MessageBox.Show("Не удалось открыть веб-версию: " + ex.Message, "Miami Graphics", MessageBoxButton.OK, MessageBoxImage.Warning);
			}
		}
		WebView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
		try
		{
			string text6 = Path.Combine(AppContext.BaseDirectory, "gunsmith");
			if (Directory.Exists(text6))
			{
				SupabaseCustomGunRepository customRepo = new SupabaseCustomGunRepository(supabase);
				GunsmithService service = new GunsmithService(supabaseGunpackRepository, supabase, customRepo, remoteStorage, selectedGunsInstaller, packZipCache, resolveGtaPath);
				_gunsmithApi = new GunsmithApiInterceptor(WebView.CoreWebView2, service, text6);
				_gunsmithApi.Register();
			}
		}
		catch (Exception)
		{
		}
		_splashNavigatedAt = DateTime.UtcNow;
		_splashFallback = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(2.0)
		};
		_splashFallback.Tick += (object? _, EventArgs _) =>
		{
			double totalMilliseconds = (DateTime.UtcNow - _splashNavigatedAt).TotalMilliseconds;
			if ((_webViewNavigated && totalMilliseconds >= 3000.0) || totalMilliseconds >= 25000.0)
			{
				_splashFallback?.Stop();
				RequestHideSplashOverlay();
			}
		};
		_splashFallback.Start();
		Task.Run(async () =>
		{
			await bridge.GetServerStatusAsync();
		});
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				string marker = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "stub_sanation_v1.done");
				if (!File.Exists(marker))
				{
					await Task.Delay(TimeSpan.FromSeconds(20.0));
					InjectResultDto injectResultDto = await bridge.SelectedGunsSanationHealAsync();
					if ((object)injectResultDto == null)
					{
						File.WriteAllText(marker, "no-op " + DateTime.UtcNow.ToString("O"));
					}
					else if (injectResultDto.Success)
					{
						File.WriteAllText(marker, "healed " + DateTime.UtcNow.ToString("O"));
					}
				}
			}
			catch (Exception)
			{
			}
		});
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				await Task.Delay(TimeSpan.FromSeconds(15.0));
				await bridge.StaleBaseStartupHealAsync();
			}
			catch (Exception)
			{
			}
		});
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				await Task.Delay(TimeSpan.FromSeconds(20.0));
				await bridge.MinimapBlipSheetsStartupHealAsync();
			}
			catch (Exception)
			{
			}
		});
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				await Task.Delay(TimeSpan.FromSeconds(30.0));
				await bridge.RetiredOwnPacksStartupHealAsync();
			}
			catch (Exception)
			{
			}
		});
		Task.Run(async () =>
		{
			try
			{
				await Task.Delay(TimeSpan.FromSeconds(45.0));
				bridge.UpdateRpfCompactStartupCheck();
			}
			catch (Exception)
			{
			}
		});
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				await Task.Delay(TimeSpan.FromSeconds(25.0));
				await bridge.RetiredOptimizationModsHealAsync();
			}
			catch (Exception)
			{
			}
		});
		Task.Run(async () =>
		{
			try
			{
				await remoteStorage.EnsureCorsAsync(CancellationToken.None);
			}
			catch (Exception)
			{
			}
		});
		try
		{
			string bigMap3dDir = AppBridge.BigMap3dDir;
			Directory.CreateDirectory(bigMap3dDir);
			RegisterBigMap3dInterceptor(bigMap3dDir);
		}
		catch (Exception)
		{
		}
		try
		{
			RegisterGunSoundInterceptor();
		}
		catch (Exception)
		{
		}
		try
		{
			RegisterGunImageInterceptor();
		}
		catch (Exception)
		{
		}
		try
		{
			RegisterArenaInterceptor();
		}
		catch (Exception)
		{
		}
		try
		{
			RegisterVegetationInterceptor();
		}
		catch (Exception)
		{
		}
		try
		{
			RegisterClothingInterceptor();
		}
		catch (Exception)
		{
		}
		try
		{
			RegisterArmorInterceptor();
		}
		catch (Exception)
		{
		}
		try
		{
			RegisterBridgeResourcesInterceptor();
		}
		catch (Exception)
		{
		}
		await RegisterPartnerScriptAsync();
		if (DevMode.Enabled)
		{
			Title = "Miami Graphics - DEV";
			WebView.CoreWebView2.Navigate("http://localhost:5173");
			return;
		}
		string path3 = Path.Combine(AppContext.BaseDirectory, "ui", "index.html");
		if (File.Exists(path3))
		{
			string directoryName = Path.GetDirectoryName(path3);
			List<string> list = new List<string>();
			try
			{
				foreach (Match item in Regex.Matches(File.ReadAllText(path3), "(?:src|href)=\"\\./(assets/[^\"]+)\""))
				{
					string value2 = item.Groups[1].Value;
					if (!File.Exists(Path.Combine(directoryName, value2.Replace('/', Path.DirectorySeparatorChar))))
					{
						list.Add(value2);
					}
				}
			}
			catch (Exception ex13)
			{
				SessionLog.Error("wv2", "ui integrity probe failed", ex13);
			}
			if (list.Count > 0)
			{
				SessionLog.Error("wv2", "ui/ is incomplete - missing: " + string.Join(", ", list));
				_showingInternalPage = true;
				WebView.CoreWebView2.NavigateToString(GetBrokenUiHtml(list));
			}
			else
			{
				WebView.CoreWebView2.SetVirtualHostNameToFolderMapping("app.huntergraphics.local", directoryName, CoreWebView2HostResourceAccessKind.DenyCors);
				WebView.CoreWebView2.Navigate("https://app.huntergraphics.local/index.html");
			}
		}
		else
		{
			SessionLog.Error("wv2", "ui/index.html is missing - installation is incomplete");
			_showingInternalPage = true;
			WebView.CoreWebView2.NavigateToString(GetMissingUiHtml());
		}
		bool TryLoad(string dir, string tag)
		{
			try
			{
				GTA5Constants.LoadFromPath(dir);
				byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
				int num;
				if (pC_NG_KEYS != null && pC_NG_KEYS.Length > 0)
				{
					byte[] array2 = pC_NG_KEYS[0];
					num = ((array2 != null && array2.Length > 0) ? 1 : 0);
				}
				else
				{
					num = 0;
				}
				bool flag2 = (byte)num != 0;
				StringBuilder stringBuilder9 = keyLog;
				StringBuilder stringBuilder10 = stringBuilder9;
				StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(17, 3, stringBuilder9);
				handler2.AppendLiteral("LoadFromPath[");
				handler2.AppendFormatted(tag);
				handler2.AppendLiteral("] ");
				handler2.AppendFormatted(dir);
				handler2.AppendLiteral(": ");
				handler2.AppendFormatted(flag2 ? "OK - PC_NG_KEYS populated" : "RETURNED but PC_NG_KEYS still null/empty");
				stringBuilder10.AppendLine(ref handler2);
				return flag2;
			}
			catch (Exception ex14)
			{
				StringBuilder stringBuilder9 = keyLog;
				StringBuilder stringBuilder11 = stringBuilder9;
				StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(25, 4, stringBuilder9);
				handler2.AppendLiteral("LoadFromPath[");
				handler2.AppendFormatted(tag);
				handler2.AppendLiteral("] ");
				handler2.AppendFormatted(dir);
				handler2.AppendLiteral(": THREW ");
				handler2.AppendFormatted(ex14.GetType().Name);
				handler2.AppendLiteral(": ");
				handler2.AppendFormatted(ex14.Message);
				stringBuilder11.AppendLine(ref handler2);
				return false;
			}
		}
	}

	private void OnMainFrameNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs args)
	{
		string text = args.Uri ?? string.Empty;
		Uri.TryCreate(text, UriKind.Absolute, out Uri result);
		if ((object)result != null && WebViewBridgeHost.IsAppOrigin(result))
		{
			_appBridge?.OnUiNavigating();
			return;
		}
		if (_showingInternalPage && (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("about:", StringComparison.OrdinalIgnoreCase)))
		{
			_appBridge?.OnUiNavigating();
			return;
		}
		args.Cancel = true;
		if ((object)result != null && (result.Scheme == Uri.UriSchemeHttps || result.Scheme == Uri.UriSchemeHttp))
		{
			SessionLog.Warn("wv2", "переход главного фрейма на " + result.Host + " отменён - открываю во внешнем браузере");
			WebViewBridgeHost.TryOpenExternalUrl(result.AbsoluteUri, "navigation");
		}
		else
		{
			SessionLog.Warn("wv2", "переход главного фрейма отменён: " + ClipForLog(text));
		}
	}

	private static string ClipForLog(string? s)
	{
		if (!string.IsNullOrEmpty(s))
		{
			if (s.Length > 200)
			{
				return s.Substring(0, 200) + "…";
			}
			return s;
		}
		return "<пусто>";
	}

	private async Task InitializeWebView2Async()
	{
		string text = await Task.Run(() => FindBundledWebView2RuntimeFolder());
		string availableWebView2Version = GetAvailableWebView2Version(text);
		if (string.IsNullOrWhiteSpace(availableWebView2Version))
		{
			throw new InvalidOperationException("Microsoft Edge WebView2 Runtime is not installed.");
		}
		if (WebView.CoreWebView2 == null)
		{
			string webViewUserDataFolder = GetWebViewUserDataFolder();
			Directory.CreateDirectory(webViewUserDataFolder);
			string text2 = (DevMode.Enabled ? _devBrowserArgs : "");
			GpuAccelSettings.WaitForPreviousBrowser();
			string gpuProfile;
			if (File.Exists(SoftwareRenderFlagPath))
			{
				gpuProfile = "fallback";
				SessionLog.Info("wv2", "software-render flag present - starting with --disable-gpu");
				text2 = (string.IsNullOrWhiteSpace(text2) ? "--disable-gpu --disable-gpu-compositing" : (text2 + " --disable-gpu --disable-gpu-compositing"));
				string[] array = new string[3]
				{
					"GPUCache",
					"ShaderCache",
					Path.Combine("Default", "GPUCache")
				};
				foreach (string path in array)
				{
					try
					{
						string path2 = Path.Combine(webViewUserDataFolder, path);
						if (Directory.Exists(path2))
						{
							Directory.Delete(path2, recursive: true);
						}
					}
					catch (Exception)
					{
					}
				}
			}
			else
			{
				gpuProfile = GpuAccelSettings.ReadMode();
				string text3 = GpuAccelSettings.PrepareForStart(gpuProfile, text, availableWebView2Version);
				if (!string.IsNullOrWhiteSpace(text3))
				{
					SessionLog.Info("wv2", "gpu mode " + gpuProfile + ": " + text3);
					text2 = (string.IsNullOrWhiteSpace(text2) ? text3 : (text2 + " " + text3));
				}
			}
			text2 = (string.IsNullOrWhiteSpace(text2) ? "--disable-features=HardwareMediaKeyHandling,MediaSessionService" : (text2 + " --disable-features=HardwareMediaKeyHandling,MediaSessionService"));
			CoreWebView2Environment webViewEnvironment = await CoreWebView2Environment.CreateAsync(text, webViewUserDataFolder, new CoreWebView2EnvironmentOptions
			{
				AdditionalBrowserArguments = text2
			});
			await WebView.EnsureCoreWebView2Async(webViewEnvironment);
			GpuAccelSettings.MarkApplied(gpuProfile);
			if (gpuProfile == "high")
			{
				GpuAccelSettings.ReleaseAfterGpuStartAsync(webViewEnvironment);
			}
		}
		HardenEmbeddedBrowser();
		try
		{
			await WebView.CoreWebView2.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache);
		}
		catch (Exception)
		{
		}
		Task assetIndexWarm = _assetIndexWarm;
		if (assetIndexWarm != null)
		{
			try
			{
				await assetIndexWarm;
			}
			catch (Exception)
			{
			}
		}
		new WebView2BypassInterceptor(WebView.CoreWebView2, _assetCache).Register();
	}

	private static string? FindBundledWebView2RuntimeFolder()
	{
		SetWebView2RuntimeHold(null);
		if (!_preferFixedWebView2Runtime && !string.IsNullOrWhiteSpace(GetAvailableWebView2Version()))
		{
			return null;
		}
		string[] array = new string[4]
		{
			LocalWebView2RuntimeRoot,
			Path.Combine(AppContext.BaseDirectory, "WebView2Runtime"),
			Path.Combine(AppContext.BaseDirectory, "redist", "WebView2Runtime"),
			Path.Combine(AppContext.BaseDirectory, "..", "redist", "WebView2Runtime")
		};
		foreach (string path in array)
		{
			string fullPath;
			try
			{
				fullPath = Path.GetFullPath(path);
			}
			catch
			{
				continue;
			}
			if (!Directory.Exists(fullPath))
			{
				continue;
			}
			string text;
			try
			{
				text = LocateWebView2RuntimeExeFolder(fullPath);
			}
			catch (Exception ex)
			{
				SessionLog.Warn("wv2", $"рантайм WebView2 в {fullPath} пропущен: папку не прочитать ({ex.GetType().Name}: {ex.Message})");
				continue;
			}
			if (text == null)
			{
				continue;
			}
			bool flag = string.Equals(fullPath.TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(LocalWebView2RuntimeRoot).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
			ProtectedExecDir.Hold hold = null;
			try
			{
				string text2 = null;
				bool flag2;
				if (flag)
				{
					hold = ProtectedExecDir.HoldTrusted(fullPath, "WebView2Runtime");
					flag2 = hold != null;
					if (flag2)
					{
						text = LocateWebView2RuntimeExeFolder(fullPath);
					}
				}
				else
				{
					ElevatedFolders.ProtectResult protectResult = ElevatedFolders.CheckForExec(fullPath);
					flag2 = protectResult.SafeToExecute;
					text2 = protectResult.Error;
				}
				if (!flag2 || text == null)
				{
					SessionLog.Warn("wv2", "рантайм WebView2 в " + fullPath + " пропущен: папка не закрыта от записи без прав администратора" + (string.IsNullOrEmpty(text2) ? "" : (" (" + text2 + ")")));
					continue;
				}
				if (!IsMicrosoftSignedWebView2Runtime(text, out string why))
				{
					SessionLog.Warn("wv2", "рантайм WebView2 в " + text + " пропущен: " + why);
					continue;
				}
				if (hold != null)
				{
					SetWebView2RuntimeHold(hold);
					hold = null;
				}
				return text;
			}
			finally
			{
				hold?.Dispose();
			}
		}
		return null;
	}

	private static void SetWebView2RuntimeHold(ProtectedExecDir.Hold? hold)
	{
		ProtectedExecDir.Hold webView2RuntimeHold;
		lock (_webView2RuntimeHoldGate)
		{
			webView2RuntimeHold = _webView2RuntimeHold;
			_webView2RuntimeHold = hold;
		}
		if (webView2RuntimeHold != hold)
		{
			webView2RuntimeHold?.Dispose();
		}
	}

	private static string? LocateWebView2RuntimeExeFolder(string root)
	{
		if (File.Exists(Path.Combine(root, "msedgewebview2.exe")))
		{
			return root;
		}
		return Directory.EnumerateDirectories(root, "*", SearchOption.TopDirectoryOnly).FirstOrDefault((string dir) => File.Exists(Path.Combine(dir, "msedgewebview2.exe")));
	}

	private static bool IsMicrosoftSignedWebView2Runtime(string folder, out string why)
	{
		lock (_verifiedWebView2Runtimes)
		{
			if (_verifiedWebView2Runtimes.Contains(folder))
			{
				why = "";
				return true;
			}
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		if (!Authenticode.IsSignedBy(Path.Combine(folder, "msedgewebview2.exe"), "Microsoft Corporation"))
		{
			why = "msedgewebview2.exe без подписи Microsoft";
			return false;
		}
		int num = 0;
		try
		{
			EnumerationOptions enumerationOptions = new EnumerationOptions
			{
				RecurseSubdirectories = true,
				AttributesToSkip = FileAttributes.None,
				IgnoreInaccessible = false
			};
			string value = "WidevineCdm" + Path.DirectorySeparatorChar;
			foreach (string item in Directory.EnumerateFiles(folder, "*", enumerationOptions))
			{
				string extension = Path.GetExtension(item);
				if (extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) || extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
				{
					string relativePath = Path.GetRelativePath(folder, item);
					if (!(relativePath.StartsWith(value, StringComparison.OrdinalIgnoreCase) ? Authenticode.IsSignedBy(item, "Microsoft Corporation", "Google LLC") : Authenticode.IsSignedBy(item, "Microsoft Corporation")))
					{
						why = relativePath + " без подписи Microsoft";
						return false;
					}
					num++;
				}
			}
		}
		catch (Exception ex)
		{
			why = "не удалось проверить файлы рантайма: " + ex.Message;
			return false;
		}
		SessionLog.Info("wv2", $"рантайм WebView2 в {folder}: подписи {num} exe/dll проверены за {stopwatch.ElapsedMilliseconds} мс");
		lock (_verifiedWebView2Runtimes)
		{
			_verifiedWebView2Runtimes.Add(folder);
		}
		why = "";
		return true;
	}

	private static string? GetAvailableWebView2Version(string? browserExecutableFolder = null)
	{
		try
		{
			return CoreWebView2Environment.GetAvailableBrowserVersionString(browserExecutableFolder);
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static async Task<bool> TryRepairWebView2RuntimeAsync(Exception startupError, Action<string> onStatus)
	{
		if (!(await Task.Run(() => LooksLikeWebView2RuntimeProblem(startupError))))
		{
			return false;
		}
		if (!_preferFixedWebView2Runtime && !string.IsNullOrWhiteSpace(GetAvailableWebView2Version()))
		{
			_preferFixedWebView2Runtime = true;
			string text = await Task.Run(() => FindBundledWebView2RuntimeFolder());
			if (text != null)
			{
				SessionLog.Warn("wv2", "общий рантайм WebView2 не завёлся - пробую свой: " + text);
				return true;
			}
			_preferFixedWebView2Runtime = false;
		}
		onStatus(Loc.T("progress.splash.webView2FindingInstaller"));
		string text2 = await ResolveWebView2BootstrapperAsync();
		if (text2 != null)
		{
			FileStream fileStream = HoldIfMicrosoftSigned(text2, "установщик WebView2");
			if (fileStream != null)
			{
				try
				{
					ProcessStartInfo startInfo = new ProcessStartInfo
					{
						FileName = text2,
						Arguments = "/silent /install",
						UseShellExecute = false,
						CreateNoWindow = true
					};
					Process process;
					try
					{
						process = Process.Start(startInfo);
					}
					finally
					{
						fileStream.Dispose();
					}
					using Process process2 = process;
					if (process2 != null)
					{
						onStatus(Loc.T("progress.splash.webView2InstallingRuntime"));
						using (CancellationTokenSource waitCts = new CancellationTokenSource(WebView2BootstrapperWait))
						{
							_ = 3;
							try
							{
								await process2.WaitForExitAsync(waitCts.Token);
							}
							catch (OperationCanceledException)
							{
								SessionLog.Warn("wv2", $"установщик Microsoft не завершился за {WebView2BootstrapperWait.TotalMinutes:F0} мин - " + "снимаем его и уходим на наше зеркало");
								try
								{
									process2.Kill(entireProcessTree: true);
								}
								catch
								{
								}
							}
						}
						try
						{
						}
						catch
						{
						}
						await Task.Delay(1200);
						if (!string.IsNullOrWhiteSpace(GetAvailableWebView2Version(await Task.Run(() => FindBundledWebView2RuntimeFolder()))))
						{
							return true;
						}
					}
				}
				catch (Exception)
				{
				}
			}
		}
		return await TryInstallRuntimeFromMirrorZipAsync(onStatus);
	}

	private static FileStream? HoldIfMicrosoftSigned(string path, string what)
	{
		FileStream fileStream;
		try
		{
			fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		}
		catch (Exception ex)
		{
			SessionLog.Warn("wv2", $"{what}: файл не открыть ({ex.Message}): {path}");
			return null;
		}
		if (Authenticode.IsSignedBy(path, "Microsoft Corporation"))
		{
			return fileStream;
		}
		fileStream.Dispose();
		SessionLog.Warn("wv2", what + ": нет подписи Microsoft - не запускаю: " + path);
		return null;
	}

	private static async Task<bool> TryInstallRuntimeFromMirrorZipAsync(Action<string> onStatus)
	{
		_ = 6;
		try
		{
			string[] array = new string[4] { "cdn.miamigraphicsstorage.uk", "miamigraphicsstorage.uk", "pub-f3641b214c164277964c1e92c826b19b.r2.dev", "ru.miamigraphicsstorage.uk" };
			MemoryStream zip = null;
			string[] array2 = array;
			foreach (string text in array2)
			{
				string requestUri = "https://" + text + "/webview2/WebView2Runtime.x64.zip";
				MemoryStream body = null;
				try
				{
					onStatus(Loc.T("progress.splash.webView2DownloadingRuntime"));
					using HttpClient http = HttpClientFactory.CreateFragmenting(WebView2MirrorWait);
					using CancellationTokenSource headerCts = new CancellationTokenSource(TimeSpan.FromSeconds(90.0));
					using HttpResponseMessage resp = await http.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, headerCts.Token);
					resp.EnsureSuccessStatusCode();
					using CancellationTokenSource bodyCts = new CancellationTokenSource(WebView2MirrorWait);
					long totalBytes = resp.Content.Headers.ContentLength.GetValueOrDefault();
					if (totalBytes > 734003200)
					{
						throw new InvalidDataException($"архив {totalBytes / 1048576} МБ - больше потолка");
					}
					body = ((totalBytes > 0) ? new MemoryStream((int)totalBytes) : new MemoryStream());
					await using (Stream src = await resp.Content.ReadAsStreamAsync(bodyCts.Token))
					{
						byte[] buffer = new byte[1048576];
						long received = 0L;
						int lastShownMb = -1;
						int num;
						while ((num = await src.ReadAsync(buffer, bodyCts.Token)) > 0)
						{
							received += num;
							if (received > 734003200)
							{
								throw new InvalidDataException("архив больше потолка");
							}
							body.Write(buffer, 0, num);
							int num2 = (int)(received / 1048576);
							if (num2 != lastShownMb)
							{
								lastShownMb = num2;
								onStatus((totalBytes > 0) ? Loc.T("progress.splash.webView2DownloadedOfMb", ("done", num2), ("total", totalBytes / 1048576)) : Loc.T("progress.splash.webView2DownloadedMb", ("done", num2)));
							}
						}
					}
					zip = body;
					body = null;
				}
				catch (Exception)
				{
					continue;
				}
				finally
				{
					body?.Dispose();
				}
				break;
			}
			if (zip == null)
			{
				return false;
			}
			MemoryStream zipData = zip;
			try
			{
				if (!string.IsNullOrEmpty(""))
				{
					string text2 = Convert.ToHexString(SHA256.HashData(zipData.GetBuffer().AsSpan(0, (int)zipData.Length)));
					if (!text2.Equals("", StringComparison.OrdinalIgnoreCase))
					{
						SessionLog.Error("wv2", "архив рантайма WebView2 с зеркала отклонён: SHA-256 " + text2 + " не совпал с эталоном");
						return false;
					}
				}
				else
				{
					SessionLog.Warn("wv2", "эталон SHA-256 архива рантайма не закреплён - принимаю только по подписи Microsoft на каждом exe/dll");
				}
				string runtimeRoot = LocalWebView2RuntimeRoot;
				lock (_verifiedWebView2Runtimes)
				{
					_verifiedWebView2Runtimes.Clear();
				}
				SetWebView2RuntimeHold(null);
				onStatus(Loc.T("progress.splash.webView2Extracting"));
				string why = "";
				string text3;
				try
				{
					text3 = await Task.Run(() => ExtractAndVerifyMirrorRuntime(zipData, runtimeRoot, out why));
				}
				catch (Exception ex2)
				{
					text3 = null;
					why = "распаковка не удалась: " + ex2.Message;
				}
				if (text3 == null)
				{
					lock (_verifiedWebView2Runtimes)
					{
						_verifiedWebView2Runtimes.Clear();
					}
					bool flag = ProtectedExecDir.Wipe(runtimeRoot, "WebView2Runtime");
					SessionLog.Error("wv2", "рантайм WebView2 с зеркала отклонён: " + why + (flag ? " - папка удалена" : " - папку удалить не вышло"));
					return false;
				}
				await Task.Delay(300);
				return !string.IsNullOrWhiteSpace(GetAvailableWebView2Version(await Task.Run(() => FindBundledWebView2RuntimeFolder())));
			}
			finally
			{
				if (zipData != null)
				{
					((IDisposable)zipData).Dispose();
				}
			}
		}
		catch (Exception ex3)
		{
			SessionLog.Error("wv2", "mirror fallback failed", ex3);
			return false;
		}
	}

	private static string? ExtractAndVerifyMirrorRuntime(MemoryStream zip, string runtimeRoot, out string why)
	{
		using ProtectedExecDir.Hold hold = ProtectedExecDir.CreateFresh(runtimeRoot, "WebView2Runtime");
		if (hold == null)
		{
			why = "запертую папку под рантайм создать не вышло (причина выше в журнале)";
			return null;
		}
		zip.Position = 0L;
		using (ZipArchive archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true))
		{
			ProtectedExecDir.ExtractZip(archive, runtimeRoot, null, CancellationToken.None);
		}
		if (!ProtectedExecDir.FinishFresh(hold, "WebView2Runtime"))
		{
			why = "распакованное не прошло проверку защиты папки";
			return null;
		}
		string text = LocateWebView2RuntimeExeFolder(runtimeRoot);
		if (text == null)
		{
			why = "в архиве нет msedgewebview2.exe";
			return null;
		}
		return IsMicrosoftSignedWebView2Runtime(text, out why) ? text : null;
	}

	private static bool LooksLikeWebView2RuntimeProblem(Exception ex)
	{
		for (Exception ex2 = ex; ex2 != null; ex2 = ex2.InnerException)
		{
			if (ex2 is WebView2RuntimeNotFoundException)
			{
				return true;
			}
			string message = ex2.Message;
			if (message.Contains("compatible WebView2 Runtime", StringComparison.OrdinalIgnoreCase) || message.Contains("WebView2 Runtime", StringComparison.OrdinalIgnoreCase) || message.Contains("msedgewebview2", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return string.IsNullOrWhiteSpace(GetAvailableWebView2Version(FindBundledWebView2RuntimeFolder()));
	}

	private static async Task<string?> ResolveWebView2BootstrapperAsync()
	{
		string[] array = new string[3]
		{
			Path.Combine(AppContext.BaseDirectory, "redist", "MicrosoftEdgeWebView2Setup.exe"),
			Path.Combine(AppContext.BaseDirectory, "MicrosoftEdgeWebView2Setup.exe"),
			Path.Combine(AppContext.BaseDirectory, "..", "redist", "MicrosoftEdgeWebView2Setup.exe")
		};
		for (int i = 0; i < array.Length; i++)
		{
			string fullPath = Path.GetFullPath(array[i]);
			if (File.Exists(fullPath))
			{
				return fullPath;
			}
		}
		try
		{
			string tempPath = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "MicrosoftEdgeWebView2Setup.exe");
			Directory.CreateDirectory(Path.GetDirectoryName(tempPath));
			using HttpClient http = HttpClientFactory.CreateFragmenting(TimeSpan.FromSeconds(45.0));
			using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromMinutes(2.0));
			string result;
			await using (Stream src = await http.GetStreamAsync("https://go.microsoft.com/fwlink/p/?LinkId=2124703", cts.Token))
			{
				string text;
				await using (FileStream dst = File.Create(tempPath))
				{
					await src.CopyToAsync(dst, cts.Token);
					text = tempPath;
				}
				result = text;
			}
			return result;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private void RegisterBigMap3dInterceptor(string bigmap3dDir)
	{
		string root = Path.GetFullPath(bigmap3dDir);
		WebView.CoreWebView2.AddWebResourceRequestedFilter("https://bigmap3d.huntergraphics.local/*", CoreWebView2WebResourceContext.All);
		WebView.CoreWebView2.WebResourceRequested += (object? _, CoreWebView2WebResourceRequestedEventArgs args) =>
		{
			Uri uri;
			try
			{
				uri = new Uri(args.Request.Uri);
			}
			catch
			{
				return;
			}
			if (!string.Equals(uri.Host, "bigmap3d.huntergraphics.local", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			CoreWebView2Environment environment = WebView.CoreWebView2.Environment;
			try
			{
				string text = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
				string fullPath = Path.GetFullPath(Path.Combine(root, text.Replace('/', Path.DirectorySeparatorChar)));
				if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
				{
					args.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", "Access-Control-Allow-Origin: *");
				}
				else
				{
					byte[] buffer = File.ReadAllBytes(fullPath);
					args.Response = environment.CreateWebResourceResponse(new MemoryStream(buffer, writable: false), 200, "OK", "Content-Type: model/gltf-binary\r\nCache-Control: max-age=86400\r\nAccess-Control-Allow-Origin: *");
				}
			}
			catch (Exception)
			{
				try
				{
					args.Response = environment.CreateWebResourceResponse(null, 500, "Internal Server Error", "Access-Control-Allow-Origin: *");
				}
				catch
				{
				}
			}
		};
	}

	private void RegisterGunSoundInterceptor()
	{
		WebView.CoreWebView2.AddWebResourceRequestedFilter("https://gunsnd.huntergraphics.local/*", CoreWebView2WebResourceContext.All);
		WebView.CoreWebView2.WebResourceRequested += (object? _, CoreWebView2WebResourceRequestedEventArgs args) =>
		{
			Uri uri;
			try
			{
				uri = new Uri(args.Request.Uri);
			}
			catch
			{
				return;
			}
			if (!string.Equals(uri.Host, "gunsnd.huntergraphics.local", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			CoreWebView2Environment environment = WebView.CoreWebView2.Environment;
			try
			{
				string text = AppBridge.ResolveGunSoundServePath(uri.AbsolutePath);
				if (text == null || !File.Exists(text))
				{
					args.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", "Access-Control-Allow-Origin: *");
				}
				else
				{
					byte[] buffer = File.ReadAllBytes(text);
					args.Response = environment.CreateWebResourceResponse(new MemoryStream(buffer, writable: false), 200, "OK", "Content-Type: audio/wav\r\nCache-Control: max-age=86400\r\nAccess-Control-Allow-Origin: *");
				}
			}
			catch (Exception)
			{
				try
				{
					args.Response = environment.CreateWebResourceResponse(null, 500, "Internal Server Error", "Access-Control-Allow-Origin: *");
				}
				catch
				{
				}
			}
		};
	}

	private void RegisterGunImageInterceptor()
	{
		WebView.CoreWebView2.AddWebResourceRequestedFilter("https://gunimg.huntergraphics.local/*", CoreWebView2WebResourceContext.All);
		WebView.CoreWebView2.WebResourceRequested += (object? _, CoreWebView2WebResourceRequestedEventArgs args) =>
		{
			Uri uri;
			try
			{
				uri = new Uri(args.Request.Uri);
			}
			catch
			{
				return;
			}
			if (!string.Equals(uri.Host, "gunimg.huntergraphics.local", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			CoreWebView2Environment environment = WebView.CoreWebView2.Environment;
			try
			{
				string text = AppBridge.ResolveGunImageServePath(uri.AbsolutePath);
				if (text == null || !File.Exists(text))
				{
					args.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", "Access-Control-Allow-Origin: *");
				}
				else
				{
					byte[] buffer = File.ReadAllBytes(text);
					args.Response = environment.CreateWebResourceResponse(new MemoryStream(buffer, writable: false), 200, "OK", "Content-Type: " + AppBridge.GunImageContentType(text) + "\r\nCache-Control: max-age=604800\r\nAccess-Control-Allow-Origin: *");
				}
			}
			catch (Exception)
			{
				try
				{
					args.Response = environment.CreateWebResourceResponse(null, 500, "Internal Server Error", "Access-Control-Allow-Origin: *");
				}
				catch
				{
				}
			}
		};
	}

	private void RegisterArenaInterceptor()
	{
		WebView.CoreWebView2.AddWebResourceRequestedFilter("https://arena.huntergraphics.local/*", CoreWebView2WebResourceContext.All);
		WebView.CoreWebView2.WebResourceRequested += async (object? _, CoreWebView2WebResourceRequestedEventArgs args) =>
		{
			Uri uri;
			try
			{
				uri = new Uri(args.Request.Uri);
			}
			catch
			{
				return;
			}
			if (!string.Equals(uri.Host, "arena.huntergraphics.local", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			CoreWebView2Environment env = WebView.CoreWebView2.Environment;
			CoreWebView2Deferral deferral = args.GetDeferral();
			Stopwatch clock = Stopwatch.StartNew();
			int inFlight = Interlocked.Increment(ref _arenaInFlight);
			try
			{
				string path = uri.AbsolutePath;
				var (array, text, readMs) = await Task.Run(() =>
				{
					string text2 = AppBridge.ResolveArenaServePath(path);
					if (text2 == null || !File.Exists(text2))
					{
						return ((byte[], string f, double))(null, f: text2, 0.0);
					}
					Stopwatch stopwatch = Stopwatch.StartNew();
					return (File.ReadAllBytes(text2), f: text2, stopwatch.Elapsed.TotalMilliseconds);
				});
				if (array == null || text == null)
				{
					args.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "Access-Control-Allow-Origin: *");
				}
				else
				{
					bool flag = uri.Query.Contains("v=") && (path.Contains("/geo/") || path.Contains("/tex/"));
					args.Response = env.CreateWebResourceResponse(new MemoryStream(array, writable: false), 200, "OK", $"Content-Type: {AppBridge.ArenaContentType(text)}\r\nCache-Control: {(flag ? "max-age=31536000, immutable" : "no-cache")}\r\n" + "Access-Control-Allow-Origin: *");
					NoteArenaServe(array.Length, readMs, clock.Elapsed.TotalMilliseconds, inFlight);
				}
			}
			catch (Exception)
			{
				try
				{
					args.Response = env.CreateWebResourceResponse(null, 500, "Internal Server Error", "Access-Control-Allow-Origin: *");
				}
				catch
				{
				}
			}
			finally
			{
				Interlocked.Decrement(ref _arenaInFlight);
				deferral.Complete();
			}
		};
	}

	private void NoteArenaServe(int bytes, double readMs, double totalMs, int inFlight)
	{
		lock (_arenaServeLock)
		{
			ArenaServeBurst? obj = _arenaBurst ?? (_arenaBurst = new ArenaServeBurst());
			obj.Count++;
			obj.Bytes += bytes;
			obj.ReadMs += readMs;
			obj.MaxTotalMs = Math.Max(obj.MaxTotalMs, totalMs);
			obj.MaxInFlight = Math.Max(obj.MaxInFlight, inFlight);
			obj.Totals.Add(totalMs);
			if (_arenaBurstTimer == null)
			{
				_arenaBurstTimer = new Timer((object? _) =>
				{
					FlushArenaServe();
				}, null, -1, -1);
			}
			_arenaBurstTimer.Change(2000, -1);
		}
	}

	private void FlushArenaServe()
	{
		ArenaServeBurst arenaBurst;
		lock (_arenaServeLock)
		{
			arenaBurst = _arenaBurst;
			_arenaBurst = null;
		}
		if (arenaBurst != null && arenaBurst.Count >= 20)
		{
			arenaBurst.Totals.Sort();
			double value = arenaBurst.Totals[Math.Min(arenaBurst.Totals.Count - 1, (int)((double)arenaBurst.Totals.Count * 0.95))];
			SessionLog.Info("arena", $"отдано файлов места: {arenaBurst.Count}, {(double)arenaBurst.Bytes / 1048576.0:F1} МБ за {arenaBurst.Since.Elapsed.TotalSeconds - 2.0:F1} с; чтение с диска {arenaBurst.ReadMs / 1000.0:F1} с суммарно; ответ p95 {value:F0} мс, максимум {arenaBurst.MaxTotalMs:F0} мс; одновременно до {arenaBurst.MaxInFlight}");
		}
	}

	private void HardenEmbeddedBrowser()
	{
		if (WebView.CoreWebView2 == null)
		{
			return;
		}
		bool enabled = DevMode.Enabled;
		CoreWebView2Settings settings = WebView.CoreWebView2.Settings;
		settings.AreDevToolsEnabled = enabled;
		settings.AreDefaultContextMenusEnabled = enabled;
		settings.AreBrowserAcceleratorKeysEnabled = enabled;
		settings.IsZoomControlEnabled = false;
		settings.IsPinchZoomEnabled = false;
		WebView.CoreWebView2.ContextMenuRequested += (object? _, CoreWebView2ContextMenuRequestedEventArgs args) =>
		{
			args.Handled = true;
		};
		WebView.CoreWebView2.PermissionRequested += (object? _, CoreWebView2PermissionRequestedEventArgs args) =>
		{
			if (args.PermissionKind == CoreWebView2PermissionKind.ClipboardRead)
			{
				bool flag = Uri.TryCreate(args.Uri, UriKind.Absolute, out Uri result) && WebViewBridgeHost.IsAppOrigin(result);
				args.State = (flag ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny);
				args.Handled = true;
			}
		};
	}

	private static void BlockBrowserInspectionKeys(object sender, KeyEventArgs e)
	{
		if (((e.Key == Key.System) ? e.SystemKey : e.Key) == Key.F12)
		{
			e.Handled = true;
		}
	}

	private static string GetBrokenUiHtml(IReadOnlyList<string> missing)
	{
		string text = string.Join("<br>", missing.Take(6).Select(WebUtility.HtmlEncode));
		if (missing.Count > 6)
		{
			text = text + "<br>" + H(Loc.T("dialog.brokenInstall.moreFiles", ("count", missing.Count - 6)));
		}
		string value = H(Loc.Language);
		string value2 = H(Loc.T("dialog.brokenInstall.title"));
		string value3 = H(Loc.T("dialog.brokenInstall.cause"));
		string value4 = H(Loc.T("dialog.brokenInstall.fixLabel"));
		string value5 = H(Loc.T("dialog.brokenInstall.fixSteps"));
		return $"<!doctype html>\r\n<html lang=\"{value}\">\r\n<head>\r\n<meta charset=\"utf-8\">\r\n<title>Miami Graphics - {value2}</title>\r\n<style>\r\nhtml, body {{ margin:0; padding:0; height:100%; background:#06030d; color:#fafafa; font-family: 'Segoe UI', system-ui, sans-serif; }}\r\n.wrap {{ display:flex; align-items:center; justify-content:center; height:100%; }}\r\n.card {{ max-width:600px; padding:32px; border:1px solid rgba(203,119,239,0.25); border-radius:16px; background:rgba(139,36,200,0.06); }}\r\nh1 {{ margin:0 0 12px; font-size:20px; font-weight:600; letter-spacing:0.04em; }}\r\np {{ margin:0 0 10px; color:#c9c2d4; line-height:1.55; }}\r\n.files {{ margin-top:16px; font-family:Consolas,monospace; font-size:11px; color:#7d7392; line-height:1.6; }}\r\n</style>\r\n</head>\r\n<body>\r\n<div class=\"wrap\"><div class=\"card\">\r\n<h1>{value2}</h1>\r\n<p>{value3}</p>\r\n<p><b>{value4}</b> {value5}</p>\r\n<div class=\"files\">{text}</div>\r\n</div></div>\r\n</body>\r\n</html>";
		static string H(string s)
		{
			return WebUtility.HtmlEncode(s);
		}
	}

	private static string GetMissingUiHtml()
	{
		return "<!doctype html>\r\n<html lang=\"en\">\r\n<head>\r\n<meta charset=\"utf-8\">\r\n<title>Miami Graphics - UI not built</title>\r\n<style>\r\nhtml, body { margin:0; padding:0; height:100%; background:#000; color:#fafafa; font-family: 'Segoe UI', system-ui, sans-serif; }\r\n.wrap { display:flex; align-items:center; justify-content:center; height:100%; }\r\n.card { max-width:560px; padding:32px; border:1px solid rgba(255,255,255,0.12); border-radius:16px; }\r\nh1 { margin:0 0 12px; font-size:20px; font-weight:600; letter-spacing:0.04em; }\r\np { margin:0 0 8px; color:#a8a8a8; line-height:1.5; }\r\ncode { background:rgba(255,255,255,0.06); padding:2px 6px; border-radius:4px; }\r\n</style>\r\n</head>\r\n<body>\r\n<div class=\"wrap\"><div class=\"card\">\r\n<h1>UI not built</h1>\r\n<p>Run <code>npm run build</code> in the <code>ui/</code> folder, or set environment variable <code>HG_DEV=1</code> and start <code>npm run dev</code>.</p>\r\n</div></div>\r\n</body>\r\n</html>";
	}
}
