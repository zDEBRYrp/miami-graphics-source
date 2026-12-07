using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using MiamiGraphics.Core.Update;
using MiamiGraphics.Installer.Services;
using Microsoft.Win32;

namespace MiamiGraphics.Installer;

public partial class MainWindow : Window, IComponentConnector
{
	private enum StepState
	{
		Pending,
		Active,
		Done
	}

	private sealed class StepRow
	{
		private readonly TextBlock _label;

		private readonly Ellipse _pending;

		private readonly FrameworkElement _spinner;

		private readonly FrameworkElement _done;

		private readonly FrameworkElement _owner;

		public string Id { get; }

		public FrameworkElement Element { get; }

		public StepRow(string id, string label, FrameworkElement owner)
		{
			//IL_017d: Unknown result type (might be due to invalid IL or missing references)
			Id = id;
			Grid grid = new Grid
			{
				Height = 42.0,
				Margin = new Thickness(16.0, 0.0, 16.0, 0.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(28.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			_pending = new Ellipse
			{
				Width = 14.0,
				Height = 14.0,
				StrokeThickness = 1.5,
				Stroke = (Brush)owner.FindResource("HairlineStrong"),
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Center
			};
			RotateTransform rotateTransform = new RotateTransform();
			_spinner = new System.Windows.Shapes.Path
			{
				Width = 16.0,
				Height = 16.0,
				Stretch = Stretch.None,
				Data = Geometry.Parse("M 8,1.5 A 6.5,6.5 0 1 1 1.5,8"),
				Stroke = (Brush)owner.FindResource("TextPrimary"),
				StrokeThickness = 1.8,
				StrokeStartLineCap = PenLineCap.Round,
				StrokeEndLineCap = PenLineCap.Round,
				RenderTransformOrigin = new Point(0.5, 0.5),
				RenderTransform = rotateTransform,
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Center,
				Visibility = Visibility.Collapsed
			};
			rotateTransform.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0.0, 360.0, TimeSpan.FromSeconds(0.9))
			{
				RepeatBehavior = RepeatBehavior.Forever
			});
			Grid grid2 = new Grid
			{
				Width = 16.0,
				Height = 16.0,
				Visibility = Visibility.Collapsed,
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Center
			};
			grid2.Children.Add(new Ellipse
			{
				Fill = (Brush)owner.FindResource("TextPrimary")
			});
			grid2.Children.Add(new System.Windows.Shapes.Path
			{
				Data = Geometry.Parse("M 4.6,8.2 L 7,10.5 L 11.4,5.8"),
				Stroke = (Brush)owner.FindResource("TextOnPrimary"),
				StrokeThickness = 1.7,
				StrokeStartLineCap = PenLineCap.Round,
				StrokeEndLineCap = PenLineCap.Round,
				StrokeLineJoin = PenLineJoin.Round
			});
			_done = grid2;
			_label = new TextBlock
			{
				Text = label,
				FontSize = 14.0,
				VerticalAlignment = VerticalAlignment.Center,
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			Grid.SetColumn(_label, 1);
			grid.Children.Add(_pending);
			grid.Children.Add(_spinner);
			grid.Children.Add(_done);
			grid.Children.Add(_label);
			Element = grid;
			_owner = owner;
			SetState(StepState.Pending);
		}

		public void SetState(StepState state)
		{
			_pending.Visibility = ((state != StepState.Pending) ? Visibility.Collapsed : Visibility.Visible);
			_spinner.Visibility = ((state != StepState.Active) ? Visibility.Collapsed : Visibility.Visible);
			_done.Visibility = ((state != StepState.Done) ? Visibility.Collapsed : Visibility.Visible);
			TextBlock label = _label;
			FrameworkElement owner = _owner;
			label.Foreground = (Brush)owner.FindResource(state switch
			{
				StepState.Active => (object)"TextPrimary", 
				StepState.Done => "TextSecondary", 
				_ => "TextMuted", 
			});
			_label.FontWeight = ((state == StepState.Active) ? FontWeights.SemiBold : FontWeights.Medium);
		}
	}

	private readonly InstallPipeline _installPipeline = new InstallPipeline();

	private readonly UninstallPipeline _uninstallPipeline = new UninstallPipeline();

	private readonly List<StepRow> _steps = new List<StepRow>();

	private bool _draining;

	private Task _sourceReady = Task.CompletedTask;

	private bool _sourcePicked;

	private bool _settingSource;

	private const int DwmUseImmersiveDarkMode = 20;

	private const int DwmWindowCornerPreference = 33;

	private const int DwmBorderColor = 34;

	private const int QuoteCount = 5;

	private readonly List<TextBlock> _quotes = new List<TextBlock>();

	private readonly List<Border> _quoteDots = new List<Border>();

	private readonly DispatcherTimer _quoteTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(7.0)
	};

	private int _quote = -1;

	private static bool IsDemo => ((App)Application.Current).Demo != null;

	public MainWindow()
	{
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Expected Obj, but got Unknown
		InitializeComponent();
		_installPipeline.StepStarted += OnStepStarted;
		_installPipeline.OverallProgress += OnOverall;
		_installPipeline.DetailUpdated += OnDetail;
		_installPipeline.StepCompleted += (string id, bool ok) =>
		{
			StubLog.Line("[step] " + id + ": " + (ok ? "готово" : "ОШИБКА"));
		};
		_uninstallPipeline.StepStarted += OnStepStarted;
		_uninstallPipeline.OverallProgress += OnOverall;
		_uninstallPipeline.DetailUpdated += OnDetail;
		SourceInitialized += (object? _, EventArgs _) =>
		{
			ApplyWindowFrame();
		};
		VersionText.Text = "v" + AppVersion();
		ShowFolder();
		FolderText.SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			if (e.WidthChanged)
			{
				FitFolder();
			}
		};
		DoneFolderText.SizeChanged += (object _, SizeChangedEventArgs e) =>
		{
			if (e.WidthChanged)
			{
				FitPath(DoneFolderText);
			}
		};
		BuildQuotes();
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			App app = (App)Application.Current;
			if (app.IsSilentMode && !app.IsUninstallMode)
			{
				await RunSilentInstallAsync();
			}
			else if (app.IsUninstallMode)
			{
				ShowPanel(UninstallPanel, animate: false);
			}
			else
			{
				ShowPanel(MainPanel, animate: false);
				_sourceReady = DetectSourceAsync();
				await _sourceReady;
				StartDemoAuto();
			}
		};
	}

	private async Task DetectSourceAsync()
	{
		string country = null;
		try
		{
			country = await GeoCheck.CountryAsync();
		}
		catch (Exception ex)
		{
			StubLog.Line("[geo] " + ex.Message);
		}
		bool flag = GeoCheck.IsBlocked(country);
		if (!_sourcePicked)
		{
			_settingSource = true;
			SrcRu.IsChecked = flag;
			SrcEu.IsChecked = !flag;
			_settingSource = false;
		}
	}

	private void OnSourceChanged(object sender, RoutedEventArgs e)
	{
		_installPipeline.PreferRu = SrcRu?.IsChecked == true;
		if (!_settingSource)
		{
			_sourcePicked = true;
		}
	}

	private async Task RunSilentInstallAsync()
	{
		BeginProgress(_installPipeline.Plan, draining: false);
		try
		{
			await WaitForLauncherExitAsync(((App)Application.Current).WaitForPid);
			if (!IsDemo)
			{
				try
				{
					InstallPipeline installPipeline = _installPipeline;
					installPipeline.PreferRu = await GeoCheck.IsBlockedRegionAsync();
				}
				catch
				{
				}
			}
			_installPipeline.KeepPreviousForRollback = !IsDemo;
			await RunInstallAsync();
			Logo.Complete(celebrate: true);
			if (IsDemo)
			{
				await Task.Delay(2500);
			}
			else
			{
				BootTrial.ClearBootOk();
				DateTime utcNow = DateTime.UtcNow;
				int? pid = TryLaunchInstalledApp();
				string previousVersion = _installPipeline.PreviousVersion;
				if (previousVersion != null)
				{
					await WatchBootAsync(pid, previousVersion, utcNow);
				}
			}
			Application.Current.Shutdown(0);
		}
		catch (Exception ex)
		{
			StubLog.Line($"[silent-install] FAIL: {ex}");
			if (!IsDemo)
			{
				ReportSilentFailure(ex);
			}
			Application.Current.Shutdown(1);
		}
	}

	private static async Task WaitForLauncherExitAsync(int pid)
	{
		if (pid <= 0)
		{
			return;
		}
		Process proc;
		try
		{
			proc = Process.GetProcessById(pid);
		}
		catch
		{
			return;
		}
		try
		{
			using (proc)
			{
				DateTime deadline = DateTime.UtcNow.AddSeconds(60.0);
				while (!proc.HasExited && DateTime.UtcNow < deadline)
				{
					await Task.Delay(250);
				}
				if (!proc.HasExited)
				{
					StubLog.Line($"[silent-install] launcher pid={pid} still alive after 60s - killing");
					try
					{
						proc.Kill(entireProcessTree: true);
						proc.WaitForExit(5000);
					}
					catch (Exception ex)
					{
						StubLog.Line("[silent-install] kill: " + ex.Message);
					}
				}
			}
			await Task.Delay(700);
		}
		catch (Exception ex2)
		{
			StubLog.Line("[silent-install] wait-pid: " + ex2.Message);
		}
	}

	private int? TryLaunchInstalledApp()
	{
		try
		{
			string text = System.IO.Path.Combine(_installPipeline.InstallRoot, "app", "Miami Graphics.exe");
			if (File.Exists(text))
			{
				using (Process process = Process.Start(new ProcessStartInfo
				{
					FileName = text,
					UseShellExecute = true
				}))
				{
					return process?.Id;
				}
			}
		}
		catch (Exception ex)
		{
			StubLog.Line("[silent-install] relaunch: " + ex.Message);
		}
		return null;
	}

	private async Task WatchBootAsync(int? pid, string prevVersion, DateTime trialStart)
	{
		string appDir = System.IO.Path.Combine(_installPipeline.InstallRoot, "app");
		string newVersion = AppBackup.ReadAppVersion(appDir);
		StubLog.Line($"[boot-watch] жду boot-ok {newVersion} (pid {pid}), прежняя {prevVersion}");
		try
		{
			Hide();
		}
		catch
		{
		}
		await Task.Run(() =>
		{
			using ProcessBootProbe probe = new ProcessBootProbe(appDir, pid);
			BootGuard.WatchAndRecover(probe, appDir, newVersion, prevVersion, trialStart, allowDirSwap: true, (string line) =>
			{
				StubLog.Line("[boot-watch] " + line);
			}, (string bad, string prev) =>
			{
				MessageBox.Show(Strings.T("rollback.text", ("version", bad), ("previous", prev)), Strings.T("silentFail.caption"), MessageBoxButton.OK, MessageBoxImage.Exclamation, MessageBoxResult.OK, MessageBoxOptions.DefaultDesktopOnly);
			});
		});
	}

	private void ReportSilentFailure(Exception ex)
	{
		try
		{
			string text = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "updates");
			Directory.CreateDirectory(text);
			File.WriteAllText(System.IO.Path.Combine(text, "last_update_error.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} installer {ex.Message}");
		}
		catch (Exception ex2)
		{
			StubLog.Line("[silent-install] error marker: " + ex2.Message);
		}
		if (_installPipeline.PreviousVersion != null)
		{
			string text2 = AppBackup.Restore(System.IO.Path.Combine(_installPipeline.InstallRoot, "app"), allowDirSwap: true, (string line) =>
			{
				StubLog.Line("[silent-install] " + line);
			});
			StubLog.Line((text2 == null) ? "[silent-install] прежняя версия возвращена из app.prev" : ("[silent-install] возврат из app.prev: " + text2));
		}
		try
		{
			string text3 = System.IO.Path.Combine(_installPipeline.InstallRoot, "app", "Miami Graphics.exe");
			string path = System.IO.Path.Combine(_installPipeline.InstallRoot, "app", "Miami Graphics.dll");
			if (File.Exists(text3) && File.Exists(path))
			{
				Process.Start(new ProcessStartInfo
				{
					FileName = text3,
					UseShellExecute = true
				});
			}
		}
		catch (Exception ex3)
		{
			StubLog.Line("[silent-install] old relaunch: " + ex3.Message);
		}
		try
		{
			MessageBox.Show(Strings.T("silentFail.text", ("error", ex.Message)), Strings.T("silentFail.caption"), MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		catch
		{
		}
	}

	private void OnDragMove(object sender, MouseButtonEventArgs e)
	{
		if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
		{
			DragMove();
		}
	}

	private void OnClose(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void OnMinimize(object sender, RoutedEventArgs e)
	{
		WindowState = WindowState.Minimized;
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

	private void ApplyWindowFrame()
	{
		bool flag = false;
		try
		{
			nint handle = new WindowInteropHelper(this).Handle;
			int value = 1;
			DwmSetWindowAttribute(handle, 20, ref value, 4);
			int value2 = 2;
			flag = DwmSetWindowAttribute(handle, 33, ref value2, 4) == 0;
			int value3 = 2631720;
			DwmSetWindowAttribute(handle, 34, ref value3, 4);
		}
		catch (Exception ex)
		{
			StubLog.Line("[ui] dwm: " + ex.Message);
		}
		Frame.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
	}

	private void ShowPanel(FrameworkElement panel, bool animate = true)
	{
		FrameworkElement[] array = new FrameworkElement[6] { MainPanel, ProgressPanel, DonePanel, UninstallPanel, UninstallDonePanel, ErrorPanel };
		foreach (FrameworkElement frameworkElement in array)
		{
			if (frameworkElement != panel)
			{
				frameworkElement.Visibility = Visibility.Collapsed;
			}
		}
		panel.Visibility = Visibility.Visible;
		panel.BeginAnimation(UIElement.OpacityProperty, animate ? new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(260.0))
		{
			EasingFunction = new QuadraticEase
			{
				EasingMode = EasingMode.EaseOut
			}
		} : null);
	}

	private static string AppVersion()
	{
		string text = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";
		int num = text.IndexOf('+');
		if (num <= 0)
		{
			return text;
		}
		return text.Substring(0, num);
	}

	private async void OnInstallClick(object sender, RoutedEventArgs e)
	{
		InstallBtn.IsEnabled = false;
		BeginProgress(_installPipeline.Plan, draining: false);
		try
		{
			await _sourceReady;
			await RunInstallAsync();
			FinishSteps();
			Logo.Complete(celebrate: true);
			ShowDone();
			ShowPanel(DonePanel);
		}
		catch (Exception ex)
		{
			StubLog.Line($"[install] ОШИБКА: {ex}");
			ShowError(ex);
		}
	}

	private void ShowDone()
	{
		DoneFolderText.ToolTip = _installPipeline.InstallRoot;
		FitPath(DoneFolderText);
		bool flag = File.Exists(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Miami Graphics.lnk"));
		bool flag2 = File.Exists(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "Miami Graphics.lnk"));
		if (IsDemo)
		{
			flag = (flag2 = true);
		}
		TextBlock doneShortcutsText = DoneShortcutsText;
		string key;
		if (flag & flag2)
		{
			key = "done.shortcutsBoth";
		}
		else
		{
			key = (flag ? "done.shortcutsDesktop" : "done.shortcutsStart");
		}
		doneShortcutsText.Text = Strings.T(key);
		DoneShortcutsRow.Visibility = ((!(flag | flag2)) ? Visibility.Collapsed : Visibility.Visible);
		string appDir = System.IO.Path.Combine(_installPipeline.InstallRoot, "app");
		bool demo = IsDemo;
		Task.Run(() =>
		{
			if (demo)
			{
				return 632426477L;
			}
			try
			{
				return new DirectoryInfo(appDir).EnumerateFiles("*", SearchOption.AllDirectories).Sum((FileInfo f) => f.Length);
			}
			catch (Exception ex)
			{
				StubLog.Line("[done] size: " + ex.Message);
				return 0L;
			}
		}).ContinueWith((Task<long> t) =>
		{
			if (t.Result > 0)
			{
				DoneSizeText.Text = Strings.T("done.size", ("size", Size(t.Result)));
				DoneSizeText.Visibility = Visibility.Visible;
			}
		}, TaskScheduler.FromCurrentSynchronizationContext());
	}

	private void ShowError(Exception ex)
	{
		Logo.Reset();
		ErrorMessage.Text = ex.Message;
		ShowPanel(ErrorPanel);
	}

	private void OnRetryClick(object sender, RoutedEventArgs e)
	{
		InstallBtn.IsEnabled = true;
		ShowPanel(((App)Application.Current).IsUninstallMode ? UninstallPanel : MainPanel);
	}

	private void OnLaunchClick(object sender, RoutedEventArgs e)
	{
		try
		{
			string text = System.IO.Path.Combine(_installPipeline.InstallRoot, "app", "Miami Graphics.exe");
			if (!IsDemo && File.Exists(text))
			{
				Process.Start(new ProcessStartInfo
				{
					FileName = "explorer.exe",
					Arguments = "\"" + text + "\"",
					UseShellExecute = true
				});
			}
		}
		finally
		{
			Close();
		}
	}

	private void OnOpenFolderClick(object sender, RoutedEventArgs e)
	{
		try
		{
			string text = System.IO.Path.Combine(_installPipeline.InstallRoot, "app");
			string fileName = (Directory.Exists(text) ? text : _installPipeline.InstallRoot);
			Process.Start(new ProcessStartInfo
			{
				FileName = fileName,
				UseShellExecute = true,
				Verb = "open"
			});
		}
		catch (Exception ex)
		{
			StubLog.Line("[open folder] " + ex.Message);
		}
	}

	private void OnOpenLogClick(object sender, RoutedEventArgs e)
	{
		try
		{
			string path = StubLog.Path;
			if (path != null)
			{
				Process.Start(new ProcessStartInfo
				{
					FileName = "explorer.exe",
					Arguments = (File.Exists(path) ? ("/select,\"" + path + "\"") : ("\"" + System.IO.Path.GetDirectoryName(path) + "\"")),
					UseShellExecute = true
				});
			}
		}
		catch (Exception ex)
		{
			StubLog.Line("[open log] " + ex.Message);
		}
	}

	private void OnChangeFolderClick(object sender, RoutedEventArgs e)
	{
		try
		{
			OpenFolderDialog openFolderDialog = new OpenFolderDialog
			{
				Title = Strings.T("folder.title"),
				InitialDirectory = (Directory.Exists(_installPipeline.InstallRoot) ? _installPipeline.InstallRoot : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)),
				Multiselect = false
			};
			if (openFolderDialog.ShowDialog(this) == true)
			{
				string folderName = openFolderDialog.FolderName;
				if (!string.IsNullOrWhiteSpace(folderName))
				{
					string text = EnsureMiamiFolder(folderName);
					_installPipeline.InstallRoot = text;
					StubLog.Line($"[settings] install root -> {text}  (picked '{folderName}')");
					ShowFolder();
				}
			}
		}
		catch (Exception ex)
		{
			StubLog.Line("[settings] " + ex.Message);
		}
	}

	private void ShowFolder()
	{
		FolderText.ToolTip = _installPipeline.InstallRoot;
		FitFolder();
		ShowSpace();
	}

	private void ShowSpace()
	{
		long? num = null;
		try
		{
			string pathRoot = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(_installPipeline.InstallRoot));
			if (!string.IsNullOrEmpty(pathRoot))
			{
				num = new DriveInfo(pathRoot).AvailableFreeSpace;
			}
		}
		catch (Exception ex)
		{
			StubLog.Line("[space] " + ex.Message);
		}
		long num2 = 632426477L;
		SpaceText.Text = ((!num.HasValue) ? Strings.T("main.spaceNeed", ("need", Size(num2))) : Strings.T("main.space", ("need", Size(num2)), ("free", Size(num.Value))));
		TextBlock spaceText = SpaceText;
		Brush foreground;
		if (num.HasValue)
		{
			long valueOrDefault = num.GetValueOrDefault();
			if (valueOrDefault < num2 + 294151850)
			{
				foreground = (Brush)FindResource("Err");
				goto IL_011f;
			}
		}
		foreground = (Brush)FindResource("TextFaint");
		goto IL_011f;
		IL_011f:
		spaceText.Foreground = foreground;
	}

	private static string Size(long bytes)
	{
		CultureInfo cultureInfo = new CultureInfo(Strings.Language);
		if ((double)bytes < 1073741824.0)
		{
			return Strings.T("unit.mb", ("n", (Math.Round((double)bytes / 1048576.0 / 10.0) * 10.0).ToString("0", cultureInfo)));
		}
		double num = (double)bytes / 1073741824.0;
		return Strings.T("unit.gb", ("n", num.ToString((num < 10.0) ? "0.#" : "0", cultureInfo)));
	}

	private void FitFolder()
	{
		FitPath(FolderText);
	}

	private void FitPath(TextBlock tb)
	{
		string text = (tb.Text = _installPipeline.InstallRoot);
		if (!(tb.ActualWidth <= 0.0))
		{
			string[] array = text.TrimEnd(System.IO.Path.DirectorySeparatorChar).Split(System.IO.Path.DirectorySeparatorChar);
			int num = array.Length - 2;
			while (num >= 1 && TextWidth(tb, tb.Text) > tb.ActualWidth)
			{
				tb.Text = string.Join(System.IO.Path.DirectorySeparatorChar, new string[2]
				{
					array[0],
					"…"
				}.Concat(array[^num..]));
				num--;
			}
		}
	}

	private double TextWidth(TextBlock tb, string text)
	{
		return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;
	}

	private static string EnsureMiamiFolder(string path)
	{
		if (string.Equals(System.IO.Path.GetFileName(path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)), "Miami Graphics", StringComparison.OrdinalIgnoreCase))
		{
			return path;
		}
		return System.IO.Path.Combine(path, "Miami Graphics");
	}

	private async void OnUninstallConfirm(object sender, RoutedEventArgs e)
	{
		_uninstallPipeline.WipeUserData = WipeUserDataCheckbox.IsChecked == true;
		BeginProgress(_uninstallPipeline.Plan, draining: true);
		try
		{
			await RunUninstallAsync();
			FinishSteps();
			Logo.Level = 0.0;
			ShowPanel(UninstallDonePanel);
		}
		catch (Exception ex)
		{
			StubLog.Line($"[install] ОШИБКА: {ex}");
			ShowError(ex);
		}
	}

	private void BeginProgress(IReadOnlyList<(string Id, string LabelKey)> plan, bool draining)
	{
		_draining = draining;
		ProgressScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
		ProgressScale.ScaleX = 0.0;
		ProgressPercent.Text = "0";
		ProgressDetail.Text = "";
		ProgressTitle.Text = Strings.T((plan.Count > 0) ? plan[0].LabelKey : "step.prep").ToUpperInvariant();
		StepList.Children.Clear();
		_steps.Clear();
		for (int i = 0; i < plan.Count; i++)
		{
			if (i > 0)
			{
				StepList.Children.Add(new Border
				{
					Style = (Style)FindResource("IslandDivider")
				});
			}
			StepRow stepRow = new StepRow(plan[i].Id, Strings.T(plan[i].LabelKey), this);
			_steps.Add(stepRow);
			StepList.Children.Add(stepRow.Element);
		}
		Logo.BeginFill(draining ? 1 : 0);
		ShowPanel(ProgressPanel);
	}

	private void FinishSteps()
	{
		foreach (StepRow step in _steps)
		{
			step.SetState(StepState.Done);
		}
	}

	private void OnStepStarted(string id, string label)
	{
		((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
		{
			ProgressTitle.Text = label.ToUpperInvariant();
			ProgressDetail.Text = "";
			int num = _steps.FindIndex((StepRow s) => s.Id == id);
			if (num >= 0)
			{
				for (int num2 = 0; num2 < _steps.Count; num2++)
				{
					_steps[num2].SetState((num2 < num) ? StepState.Done : ((num2 == num) ? StepState.Active : StepState.Pending));
				}
			}
		}));
	}

	private void OnOverall(double percent)
	{
		((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
		{
			double num = Math.Clamp(percent / 100.0, 0.0, 1.0);
			ProgressScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(num, TimeSpan.FromMilliseconds(300.0)));
			ProgressPercent.Text = ((int)Math.Clamp(percent, 0.0, 100.0)).ToString();
			Logo.Level = (_draining ? (1.0 - num) : num);
		}));
	}

	private void OnDetail(string text)
	{
		((DispatcherObject)this).Dispatcher.Invoke<string>((Func<string>)(() => ProgressDetail.Text = text));
	}

	private void BuildQuotes()
	{
		for (int i = 0; i < 5; i++)
		{
			TextBlock textBlock = new TextBlock
			{
				Text = Strings.T($"brand.quote{i + 1}"),
				FontSize = 17.0,
				LineHeight = 24.0,
				FontWeight = FontWeights.Medium,
				Foreground = (Brush)FindResource("TextPrimary"),
				TextWrapping = TextWrapping.Wrap,
				Opacity = 0.0
			};
			_quotes.Add(textBlock);
			QuoteHost.Children.Add(textBlock);
			int index = i;
			Border border = new Border
			{
				Width = 28.0,
				Height = 3.0,
				CornerRadius = new CornerRadius(1.5),
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				Cursor = Cursors.Hand,
				Background = (Brush)FindResource("TextPrimary"),
				Opacity = 0.16
			};
			Border border2 = new Border
			{
				Background = Brushes.Transparent,
				Padding = new Thickness(0.0, 8.0, 0.0, 8.0),
				Child = border,
				Cursor = Cursors.Hand
			};
			border2.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				ShowQuote(index);
				_quoteTimer.Stop();
				_quoteTimer.Start();
			};
			_quoteDots.Add(border);
			QuoteDots.Children.Add(border2);
		}
		_quoteTimer.Tick += (object? _, EventArgs _) =>
		{
			ShowQuote((_quote + 1) % 5);
		};
		ShowQuote((int)(DateTime.Now.Ticks / 10000000 / 7 % 5), first: true);
		_quoteTimer.Start();
		Closed += (object? _, EventArgs _) =>
		{
			_quoteTimer.Stop();
		};
	}

	private void ShowQuote(int index, bool first = false)
	{
		if (index != _quote)
		{
			for (int i = 0; i < 5; i++)
			{
				bool flag = i == index;
				_quotes[i].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(flag ? 1 : 0, TimeSpan.FromMilliseconds(first ? 600 : (flag ? 500 : 400)))
				{
					BeginTime = ((flag && !first) ? TimeSpan.FromMilliseconds(400.0) : TimeSpan.Zero)
				});
				_quoteDots[i].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(flag ? 1.0 : 0.16, TimeSpan.FromMilliseconds(500.0)));
			}
			_quote = index;
		}
	}

	private Task RunInstallAsync()
	{
		return _installPipeline.RunAsync();
	}

	private Task RunUninstallAsync()
	{
		return _uninstallPipeline.RunAsync();
	}

	private void StartDemoAuto()
	{
	}}
