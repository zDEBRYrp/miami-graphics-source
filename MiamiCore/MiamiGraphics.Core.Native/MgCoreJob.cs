using System.Threading.Tasks;

namespace MiamiGraphics.Core.Native;

public sealed class MgCoreJob
{
	private readonly MgCore _core;

	public ulong Id { get; }

	public Task<MgCoreResult> Completion { get; }

	internal MgCoreJob(MgCore core, ulong id, Task<MgCoreResult> completion)
	{
		_core = core;
		Id = id;
		Completion = completion;
	}

	public bool Cancel()
	{
		return _core.CancelJob(Id);
	}
}
