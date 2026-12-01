using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record CacheCleanupResultDto(long BeforeBytes, long AfterBytes, long FreedBytes, int DeletedEntries, bool StillOverLimit, string Reason = "freed", long ProtectedBytes = 0L, long ReclaimableBytes = 0L, long OtherBytes = 0L, IReadOnlyList<QuotaHolderDto>? Holders = null);
