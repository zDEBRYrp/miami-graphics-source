using System.IO;

namespace MiamiGraphics.Core.Services.OwnDlc;

public sealed class OwnDlcSwap
{
	private readonly string _target;

	private readonly bool _placed;

	private readonly bool _hadOld;

	private bool _done;

	public bool Present => _placed;

	public long Bytes { get; }

	internal OwnDlcSwap(string target, bool placed, bool hadOld, long bytes)
	{
		_target = target;
		_placed = placed;
		_hadOld = hadOld;
		Bytes = bytes;
	}

	public void Commit()
	{
		if (_done)
		{
			return;
		}
		_done = true;
		try
		{
			if (File.Exists(_target + ".mgold"))
			{
				File.Delete(_target + ".mgold");
			}
		}
		catch
		{
		}
		if (!_placed)
		{
			OwnDlcWriter.TryDeleteEmptyDir(Path.GetDirectoryName(_target));
		}
	}

	public void Rollback()
	{
		if (_done)
		{
			return;
		}
		_done = true;
		try
		{
			if (_placed && File.Exists(_target))
			{
				File.Delete(_target);
			}
			if (_hadOld && File.Exists(_target + ".mgold"))
			{
				File.Move(_target + ".mgold", _target);
			}
			if (!_hadOld)
			{
				OwnDlcWriter.TryDeleteEmptyDir(Path.GetDirectoryName(_target));
			}
		}
		catch
		{
		}
	}
}
