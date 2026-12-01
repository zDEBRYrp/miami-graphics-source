using System;
using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace MiamiGraphics.Core.HotSwap;

public sealed class HotSwapTransitionLock : IDisposable
{
	private sealed class Slot
	{
		public readonly object Gate = new object();

		public FileStream? Held;

		public int Depth;
	}

	private static readonly ConcurrentDictionary<string, Slot> Slots = new ConcurrentDictionary<string, Slot>(StringComparer.OrdinalIgnoreCase);

	private readonly Slot _slot;

	private bool _disposed;

	public static string LockDir { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics-HotSwap");

	public static string LockPath(string gtaRoot)
	{
		string s = Path.GetFullPath(string.IsNullOrWhiteSpace(gtaRoot) ? "." : gtaRoot).TrimEnd('\\', '/').ToUpperInvariant();
		string text = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 16).ToLowerInvariant();
		return Path.Combine(LockDir, "transition-" + text + ".lock");
	}

	private HotSwapTransitionLock(Slot slot)
	{
		_slot = slot;
	}

	public static HotSwapTransitionLock? TryEnter(string gtaRoot, TimeSpan wait)
	{
		DateTime dateTime = DateTime.UtcNow + wait;
		string text = LockPath(gtaRoot);
		Slot orAdd = Slots.GetOrAdd(text, (string _) => new Slot());
		if (!Monitor.TryEnter(orAdd.Gate, wait))
		{
			return null;
		}
		if (orAdd.Depth > 0)
		{
			orAdd.Depth++;
			return new HotSwapTransitionLock(orAdd);
		}
		while (true)
		{
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(text));
				orAdd.Held = new FileStream(text, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
				try
				{
					orAdd.Held.SetLength(0L);
					byte[] bytes = Encoding.UTF8.GetBytes($"pid {Environment.ProcessId} {DateTime.UtcNow:O}");
					orAdd.Held.Write(bytes, 0, bytes.Length);
					orAdd.Held.Flush();
				}
				catch
				{
				}
				orAdd.Depth = 1;
				return new HotSwapTransitionLock(orAdd);
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && DateTime.UtcNow < dateTime)
			{
				Thread.Sleep(50);
			}
			catch
			{
				Monitor.Exit(orAdd.Gate);
				return null;
			}
		}
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;
		if (--_slot.Depth == 0)
		{
			try
			{
				_slot.Held?.Dispose();
			}
			catch
			{
			}
			_slot.Held = null;
		}
		Monitor.Exit(_slot.Gate);
	}
}
