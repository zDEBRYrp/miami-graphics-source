#define TRACE
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.System.Disk;

public sealed class DiskGovernor : IDisposable
{
	private sealed class DiskState
	{
		public double Scale = 1.0;

		public double BusyEma = -1.0;

		public double LastBusy;

		public int ForeignCount;

		public bool Foreign;
	}

	public const double TargetBusy = 50.0;

	public const double FloorScale = 0.4;

	public const double ForeignFloorScale = 0.5;

	public const int SensorStaleMs = 5000;

	public const int TickMs = 1000;

	public const int SensorIdleMs = 20000;

	public const string KillSwitchEnv = "MG_DISK_GOVERNOR";

	private const double OverMargin = 5.0;

	private const double UnderMargin = 10.0;

	private const double Saturated = 90.0;

	private const double GrowStep = 0.05;

	private const double GrowFastStep = 0.1;

	private const double GrowFastFactor = 1.5;

	private const double MaxDrop = 0.5;

	private const double MinDrop = 0.9;

	private const double Smoothing = 0.4;

	private const double NoiseLatencyMs = 1.0;

	private const double NoiseQueue = 1.5;

	private const long OwnTrafficBytes = 8388608L;

	private const int ForeignSeconds = 4;

	private const double ForeignOver = 10.0;

	private const int MaxSensorFailures = 3;

	private static readonly Lazy<DiskGovernor> SharedLazy = new Lazy<DiskGovernor>(CreateShared, LazyThreadSafetyMode.ExecutionAndPublication);

	public static Action<string>? Log;

	private readonly Func<IDiskSensor?> _sensorFactory;

	private readonly Func<long> _now;

	private readonly Action<int, CancellationToken> _sleep;

	private readonly Func<int, CancellationToken, Task> _sleepAsync;

	private readonly bool _autoTick;

	private readonly object _gate = new object();

	private readonly object _tickGate = new object();

	private readonly Dictionary<string, DiskState> _disks = new Dictionary<string, DiskState>(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<char, long> _ownBytes = new Dictionary<char, long>();

	private IDiskSensor? _sensor;

	private Timer? _timer;

	private bool _sensorDead;

	private string? _deadReason;

	private int _failures;

	private long _lastSampleAt = -4611686018427387904L;

	private int _leases;

	private long _lastLeaseEnd = -4611686018427387904L;

	private volatile bool _fastMode;

	private volatile bool _enabled = true;

	public static DiskGovernor Shared => SharedLazy.Value;

	public bool FastMode
	{
		get
		{
			return _fastMode;
		}
		set
		{
			if (_fastMode != value)
			{
				_fastMode = value;
				Write(value ? "«Быстрая установка» включена: ограничений нет" : "«Быстрая установка» выключена: держу диск около 50 %");
			}
		}
	}

	public bool Enabled
	{
		get
		{
			return _enabled;
		}
		set
		{
			_enabled = value;
		}
	}

	public bool ShouldGovern
	{
		get
		{
			lock (_gate)
			{
				return _enabled && !_fastMode && !_sensorDead;
			}
		}
	}

	public DiskGovernor(Func<IDiskSensor?> sensorFactory, Func<long>? now = null, Action<int, CancellationToken>? sleep = null, Func<int, CancellationToken, Task>? sleepAsync = null, bool autoTick = true)
	{
		_sensorFactory = sensorFactory ?? throw new ArgumentNullException("sensorFactory");
		_now = now ?? ((Func<long>)(() => Environment.TickCount64));
		_sleep = sleep ?? ((Action<int, CancellationToken>)((int ms, CancellationToken ct) =>
		{
			if (ct.WaitHandle.WaitOne(ms))
			{
				ct.ThrowIfCancellationRequested();
			}
		}));
		_sleepAsync = sleepAsync ?? ((Func<int, CancellationToken, Task>)((int ms, CancellationToken ct) => Task.Delay(ms, ct)));
		_autoTick = autoTick;
	}

	private static DiskGovernor CreateShared()
	{
		DiskGovernor diskGovernor = new DiskGovernor(() => new PdhDiskSensor())
		{
			Enabled = !IsKilledByEnv(Environment.GetEnvironmentVariable("MG_DISK_GOVERNOR")),
			FastMode = DiskGovernorSettings.FastInstall()
		};
		if (!diskGovernor.Enabled)
		{
			Write("выключен переменной MG_DISK_GOVERNOR");
		}
		return diskGovernor;
	}

	internal static bool IsKilledByEnv(string? value)
	{
		switch ((value ?? "").Trim().ToLowerInvariant())
		{
		case "0":
		case "off":
		case "false":
		case "no":
		case "нет":
			return true;
		default:
			return false;
		}
	}

	public DiskPacer Begin(string? path, string? label = null)
	{
		return Begin(new string[1] { path }, label);
	}

	public DiskPacer Begin(IEnumerable<string?> paths, string? label = null)
	{
		HashSet<char> hashSet = new HashSet<char>();
		foreach (string path in paths)
		{
			char? c = VolumeLetter(path);
			if (c.HasValue)
			{
				char valueOrDefault = c.GetValueOrDefault();
				hashSet.Add(valueOrDefault);
			}
		}
		bool flag;
		lock (_gate)
		{
			_leases++;
			flag = _autoTick && _enabled && !_fastMode && !_sensorDead && _timer == null;
		}
		if (flag)
		{
			StartTimer();
		}
		return new DiskPacer(this, hashSet.ToArray(), label);
	}

	public double ScaleFor(string? path)
	{
		char? c = VolumeLetter(path);
		if (c.HasValue)
		{
			char valueOrDefault = c.GetValueOrDefault();
			return ScaleFor(new char[1] { valueOrDefault });
		}
		return 1.0;
	}

	internal double ScaleFor(char[] letters)
	{
		if (letters.Length == 0)
		{
			return 1.0;
		}
		lock (_gate)
		{
			if (!Fresh())
			{
				return 1.0;
			}
			double num = 1.0;
			foreach (char letter in letters)
			{
				DiskState diskState = StateFor(letter);
				if (diskState != null)
				{
					num = Math.Min(num, diskState.Scale);
				}
			}
			return num;
		}
	}

	public DiskGovernorStatus Status(string? path = null)
	{
		lock (_gate)
		{
			char? c = VolumeLetter(path);
			object obj;
			if (c.HasValue)
			{
				char valueOrDefault = c.GetValueOrDefault();
				obj = DiskNameFor(valueOrDefault);
			}
			else
			{
				obj = null;
			}
			string text = (string)obj;
			DiskState diskState = ((text != null && _disks.TryGetValue(text, out DiskState value)) ? value : null);
			bool flag = Fresh();
			return new DiskGovernorStatus(_enabled, _fastMode, !_sensorDead & flag, _deadReason, text, (flag && diskState != null) ? diskState.Scale : 1.0, (flag && diskState != null) ? new double?(diskState.LastBusy) : ((double?)null), diskState?.Foreign ?? false, _leases);
		}
	}

	public static double NextScale(double scale, double busy, double floor = 0.4, double target = 50.0)
	{
		if (busy >= 90.0)
		{
			return Math.Clamp(scale * 0.5, floor, 1.0);
		}
		if (busy > target + 5.0)
		{
			return Math.Clamp(scale * Math.Clamp(target / busy, 0.5, 0.9), floor, 1.0);
		}
		if (busy < target - 10.0)
		{
			return Math.Clamp((busy < target / 2.0) ? Math.Max(scale * 1.5, scale + 0.1) : (scale + 0.05), floor, 1.0);
		}
		return Math.Clamp(scale, floor, 1.0);
	}

	internal void Tick()
	{
		if (!Monitor.TryEnter(_tickGate))
		{
			return;
		}
		try
		{
			IDiskSensor diskSensor;
			lock (_gate)
			{
				if (_sensorDead || !_enabled || _fastMode)
				{
					StopIfIdleLocked(!_enabled || _fastMode || _sensorDead);
					return;
				}
				diskSensor = _sensor;
			}
			if (diskSensor == null)
			{
				diskSensor = OpenSensor();
				if (diskSensor == null)
				{
					return;
				}
			}
			IReadOnlyDictionary<string, DiskSample> readOnlyDictionary;
			try
			{
				readOnlyDictionary = diskSensor.Read();
				lock (_gate)
				{
					_failures = 0;
				}
			}
			catch (Exception ex)
			{
				lock (_gate)
				{
					if (++_failures >= 3)
					{
						KillSensorLocked($"датчик {diskSensor.Kind} отказал {_failures} раза подряд: {ex.GetType().Name}: {ex.Message}");
					}
					return;
				}
			}
			lock (_gate)
			{
				if (readOnlyDictionary != null && readOnlyDictionary.Count > 0)
				{
					_lastSampleAt = _now();
					Step(readOnlyDictionary);
				}
				StopIfIdleLocked(force: false);
			}
		}
		finally
		{
			Monitor.Exit(_tickGate);
		}
	}

	private void Step(IReadOnlyDictionary<string, DiskSample> sample)
	{
		foreach (var (text2, diskSample2) in sample)
		{
			if (!_disks.TryGetValue(text2, out DiskState value))
			{
				value = (_disks[text2] = new DiskState());
			}
			long num = 0L;
			foreach (char item in LettersOfDisk(text2))
			{
				if (_ownBytes.TryGetValue(item, out var value2))
				{
					num += value2;
				}
			}
			double num2 = diskSample2.BusyPercent;
			if (num < 8388608 && diskSample2.LatencyMs <= 1.0 && diskSample2.QueueLength <= 1.5)
			{
				num2 = Math.Min(num2, 50.0);
			}
			value.LastBusy = diskSample2.BusyPercent;
			value.BusyEma = ((value.BusyEma < 0.0) ? num2 : (value.BusyEma * 0.4 + num2 * 0.6));
			double num3 = (value.Foreign ? 0.5 : 0.4);
			if (value.Scale <= num3 + 1E-06 && value.BusyEma > 60.0)
			{
				value.ForeignCount++;
			}
			else if (value.BusyEma < 50.0)
			{
				value.ForeignCount = 0;
			}
			bool flag = value.ForeignCount >= 4;
			if (flag != value.Foreign)
			{
				value.Foreign = flag;
				Write(flag ? $"{text2}: диск держит другая программа ({value.BusyEma:0} %), пишу медленнее, но не встаю" : $"{text2}: чужая нагрузка ушла ({value.BusyEma:0} %)");
			}
			value.Scale = NextScale(value.Scale, value.BusyEma, value.Foreign ? 0.5 : 0.4);
		}
		_ownBytes.Clear();
	}

	private IDiskSensor? OpenSensor()
	{
		IDiskSensor diskSensor = null;
		string text = null;
		try
		{
			diskSensor = _sensorFactory();
			if (diskSensor == null)
			{
				text = "датчика нет";
			}
			else if (!diskSensor.TryOpen())
			{
				text = "датчик " + diskSensor.Kind + " не поднялся";
				diskSensor.Dispose();
				diskSensor = null;
			}
		}
		catch (Exception ex)
		{
			text = "датчик не поднялся: " + ex.GetType().Name + ": " + ex.Message;
			try
			{
				diskSensor?.Dispose();
			}
			catch
			{
			}
			diskSensor = null;
		}
		lock (_gate)
		{
			if (diskSensor == null)
			{
				KillSensorLocked(text ?? "датчика нет");
				return null;
			}
			_sensor = diskSensor;
			return diskSensor;
		}
	}

	private void KillSensorLocked(string why)
	{
		_sensorDead = true;
		_deadReason = why;
		Write(why + " - работаю без ограничений, как раньше");
		CloseSensorLocked();
	}

	private void StopIfIdleLocked(bool force)
	{
		if (force || (_leases <= 0 && _now() - _lastLeaseEnd >= 20000))
		{
			CloseSensorLocked();
		}
	}

	private void CloseSensorLocked()
	{
		Timer timer = _timer;
		_timer = null;
		try
		{
			timer?.Dispose();
		}
		catch
		{
		}
		IDiskSensor sensor = _sensor;
		_sensor = null;
		try
		{
			sensor?.Dispose();
		}
		catch
		{
		}
		_disks.Clear();
		_lastSampleAt = -4611686018427387904L;
	}

	private void StartTimer()
	{
		lock (_gate)
		{
			if (_timer != null)
			{
				return;
			}
			_timer = new Timer((object? _) =>
			{
				try
				{
					Tick();
				}
				catch
				{
				}
			}, null, 1000, 1000);
		}
	}

	internal void Report(char[] letters, long bytes)
	{
		if (bytes <= 0 || letters.Length == 0)
		{
			return;
		}
		lock (_gate)
		{
			foreach (char key in letters)
			{
				_ownBytes[key] = (_ownBytes.TryGetValue(key, out var value) ? value : 0) + bytes;
			}
		}
	}

	internal void EndLease(DiskPacer pacer)
	{
		lock (_gate)
		{
			_leases = Math.Max(0, _leases - 1);
			_lastLeaseEnd = _now();
		}
		if (pacer.WaitedMs > 0)
		{
			string label = pacer.Label;
			if (label != null && label.Length > 0)
			{
				Write($"{label}: {(double)pacer.Bytes / 1048576.0:0} МБ за {(double)pacer.ElapsedMs / 1000.0:0.0} с, из них ждал {(double)pacer.WaitedMs / 1000.0:0.0} с, доля до {pacer.MinScale:0.00}");
			}
		}
	}

	internal long Now()
	{
		return _now();
	}

	internal void Sleep(int ms, CancellationToken ct)
	{
		_sleep(ms, ct);
	}

	internal Task SleepAsync(int ms, CancellationToken ct)
	{
		return _sleepAsync(ms, ct);
	}

	private bool Fresh()
	{
		if (_enabled && !_fastMode && !_sensorDead)
		{
			return _now() - _lastSampleAt <= 5000;
		}
		return false;
	}

	private DiskState? StateFor(char letter)
	{
		string text = DiskNameFor(letter);
		if (text == null || !_disks.TryGetValue(text, out DiskState value))
		{
			return null;
		}
		return value;
	}

	private string? DiskNameFor(char letter)
	{
		foreach (string key in _disks.Keys)
		{
			if (LettersOfDisk(key).Contains(letter))
			{
				return key;
			}
		}
		return null;
	}

	internal static IEnumerable<char> LettersOfDisk(string diskName)
	{
		string s = diskName ?? "";
		for (int i = 0; i + 1 < s.Length; i++)
		{
			if (s[i + 1] == ':' && char.IsAsciiLetter(s[i]) && (i == 0 || s[i - 1] == ' '))
			{
				yield return char.ToUpperInvariant(s[i]);
			}
		}
	}

	internal static char? VolumeLetter(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return null;
		}
		string text;
		if (!path.StartsWith("\\\\?\\", StringComparison.Ordinal))
		{
			text = path;
		}
		else
		{
			text = path.Substring(4, path.Length - 4);
		}
		string text2 = text;
		if (text2.Length < 2 || text2[1] != ':' || !char.IsAsciiLetter(text2[0]))
		{
			return null;
		}
		return char.ToUpperInvariant(text2[0]);
	}

	private static void Write(string line)
	{
		Action<string> log = Log;
		if (log == null)
		{
			Trace.WriteLine("[disk-governor] " + line);
			return;
		}
		try
		{
			log(line);
		}
		catch
		{
		}
	}

	public void Dispose()
	{
		lock (_gate)
		{
			CloseSensorLocked();
		}
	}
}
