using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Repositories;

public interface IGunSoundRepository
{
	Task<IReadOnlyList<GunSoundGunRecord>> ListGunsAsync(CancellationToken ct = default(CancellationToken));

	Task<IReadOnlyList<GunSoundVariantRecord>> ListVariantsAsync(CancellationToken ct = default(CancellationToken));

	Task<IReadOnlyList<GunSoundPackRecord>> ListPublishedPacksAsync(CancellationToken ct = default(CancellationToken));

	Task<GunSoundVariantRecord> UploadWaveAsync(byte[] wav, string weaponKey, string mode, string name, CancellationToken ct = default(CancellationToken));

	Task<IReadOnlyList<GunSoundVariantRecord>> MyVariantsAsync(CancellationToken ct = default(CancellationToken));

	Task<bool> DeleteVariantAsync(string id, CancellationToken ct = default(CancellationToken));

	Task<IReadOnlyList<GunSoundPackRecord>> MyPacksAsync(CancellationToken ct = default(CancellationToken));

	Task<GunSoundPackRecord> SavePackAsync(string? id, string name, string description, IReadOnlyDictionary<string, GunSoundPackItem> items, CancellationToken ct = default(CancellationToken));

	Task<GunSoundPackRecord> PublishPackAsync(string id, CancellationToken ct = default(CancellationToken));

	Task<GunSoundPackRecord> UnpublishPackAsync(string id, CancellationToken ct = default(CancellationToken));

	Task<bool> DeletePackAsync(string id, CancellationToken ct = default(CancellationToken));

	Task<int> LikePackAsync(string id, bool like, CancellationToken ct = default(CancellationToken));

	Task<IReadOnlyList<string>> LikedPackIdsAsync(CancellationToken ct = default(CancellationToken));

	Task<bool> ReportPackAsync(string id, string reason, CancellationToken ct = default(CancellationToken));

	Task IncrementDownloadsAsync(string id, CancellationToken ct = default(CancellationToken));

	Task<GunSoundGunRecord?> AdminGunUpsertAsync(string weaponKey, string displayName, string category, string? previewUrl, int sortOrder, bool enabled, CancellationToken ct = default(CancellationToken));

	Task<GunSoundVariantRecord> AdminVariantInsertAsync(string? weaponKey, string mode, string name, string source, string? sourceLibraryId, string waveSha256, string waveUrl, int sampleRate, int durationMs, int sizeBytes, CancellationToken ct = default(CancellationToken));

	Task<bool> AdminVariantSetStatusAsync(string id, string status, CancellationToken ct = default(CancellationToken));

	Task<bool> AdminPackSetStatusAsync(string id, string status, CancellationToken ct = default(CancellationToken));

	Task<IReadOnlyList<GunSoundPackRecord>> AdminPacksListAsync(string status, CancellationToken ct = default(CancellationToken));
}
