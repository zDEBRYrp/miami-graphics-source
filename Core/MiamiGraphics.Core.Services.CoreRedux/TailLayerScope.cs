using System;
using System.IO;
using System.Threading;
using MiamiGraphics.Core.Services.SvoyRedux;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class TailLayerScope : IDisposable
{
	private static readonly AsyncLocal<TailLayerScope?> _current;

	private readonly TailLayerScope? _prev;

	private bool _disposed;

	public static TailLayerScope? Current => _current.Value;

	public SvoyLayerView View { get; }

	public string LiveUpdateRpf { get; }

	public bool GuardLive { get; }

	public string? Fault { get; private set; }

	public int Patches { get; private set; }

	static TailLayerScope()
	{
		_current = new AsyncLocal<TailLayerScope>();
		RageArchiveWrapper7.OpenObserver = (Action<string>)Delegate.Combine(RageArchiveWrapper7.OpenObserver, (Action<string>)((string path) =>
		{
			TailLayerScope value = _current.Value;
			if (value != null && value.GuardLive && !value._disposed && SamePath(path, value.LiveUpdateRpf))
			{
				value.SetFault("tail.live_read");
			}
		}));
	}

	private TailLayerScope(SvoyLayerView view, string liveUpdateRpf, bool guardLive)
	{
		View = view;
		LiveUpdateRpf = Path.GetFullPath(liveUpdateRpf);
		GuardLive = guardLive;
		_prev = _current.Value;
		_current.Value = this;
	}

	public static TailLayerScope Enter(SvoyLayerView view, string liveUpdateRpf, bool guardLive = true)
	{
		return new TailLayerScope(view, liveUpdateRpf, guardLive);
	}

	public void SetFault(string key)
	{
		if (Fault == null)
		{
			string text = (Fault = key);
		}
	}

	internal void Captured()
	{
		Patches++;
	}

	public static TailLayerScope? For(string? archivePath)
	{
		TailLayerScope value = _current.Value;
		if (value == null || value._disposed || string.IsNullOrWhiteSpace(archivePath))
		{
			return null;
		}
		if (!SamePath(archivePath, value.LiveUpdateRpf))
		{
			return null;
		}
		return value;
	}

	public static TailLayerScope? ForGame(string? gtaRoot)
	{
		if (_current.Value == null || string.IsNullOrWhiteSpace(gtaRoot))
		{
			return null;
		}
		return For(Path.Combine(gtaRoot, "update", "update.rpf"));
	}

	public byte[]? Read(string internalPath)
	{
		try
		{
			return View.ReadDeep(internalPath);
		}
		catch (Exception ex)
		{
			SetFault("tail.read:" + ex.Message);
			return null;
		}
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			_current.Value = _prev;
		}
	}

	private static bool SamePath(string a, string b)
	{
		try
		{
			return string.Equals(Path.GetFullPath(a), b, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}
}
