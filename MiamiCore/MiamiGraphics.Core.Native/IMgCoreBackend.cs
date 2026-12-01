using System;

namespace MiamiGraphics.Core.Native;

internal interface IMgCoreBackend
{
	string Version { get; }

	string Path { get; }

	bool OutOfProcess { get; }

	bool SupportsFeed { get; }

	MgCoreJob Start(MgCore owner, string op, string argsJson, IProgress<MgCoreProgress>? progress);

	bool Cancel(ulong id);

	string LastError();

	int Feed(ulong job, ulong offset, ReadOnlySpan<byte> data);

	int FeedEnd(ulong job, uint flags);
}
