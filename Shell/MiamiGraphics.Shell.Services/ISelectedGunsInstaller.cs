using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Bridge;
using MiamiGraphics.Shell.Admin;

namespace MiamiGraphics.Shell.Services;

public interface ISelectedGunsInstaller
{
	public delegate void EmitProgress(string phase, int percent, string? errorMessage, string? detailMessage);

	Task<List<SelectedGun>> ListInstalledAsync();

	Task<bool> IsInstalledAsync(string internalName);

	Task<bool> HasAnySelectedAsync();

	Task<bool> HasStandaloneGunFilesAsync();

	Task<InjectResultDto> InstallGunAsync(string gunpackId, string internalName, EmitProgress emit, CancellationToken ct);

	Task<InjectResultDto> RemoveGunAsync(string internalName, EmitProgress emit, CancellationToken ct);

	Task<InjectResultDto> RebuildAsync(EmitProgress emit, CancellationToken ct);

	Task SetVanillaSlotsAsync(string? packId, IReadOnlyCollection<string>? internalNames);

	Task<VerifyReport> VerifyAsync();

	Task<InjectResultDto> UninstallAllAsync(EmitProgress emit, CancellationToken ct);

	Task<InjectResultDto> ApplyStandaloneCustomAsync(string internalName, string displayName, string packId, IReadOnlyDictionary<string, byte[]> gunFilesByName, EmitProgress emit, CancellationToken ct);

	Task<InjectResultDto> ApplyStandaloneAnimAsync(string internalName, string displayName, string packId, IReadOnlyDictionary<string, byte[]> gunFilesByName, IReadOnlyList<TargetDlcEditor.AnimLooseFile> looseFiles, (string DlcName, string RelPath, byte[] Bytes)? updateRpfPatch, EmitProgress emit, CancellationToken ct);

	Task<byte[]?> BuildBytesFromStateAsync(CancellationToken ct);

	Task<CustomSkinAppliedDto?> GetCustomSkinAsync();

	Task SetCustomSkinAsync(string internalName, string displayName, string packId);

	Task<InjectResultDto> RemoveCustomSkinAsync(EmitProgress emit, CancellationToken ct);

	Task<List<CustomSkinEntry>> GetCustomsAsync();

	Task AddOrReplaceCustomAsync(string internalName, string displayName, string packId, IReadOnlyDictionary<string, byte[]> files);

	Task<InjectResultDto> RemoveCustomAsync(string internalName, EmitProgress emit, CancellationToken ct);

	Task ForgetCustomAsync(string internalName);

	Task<bool> ReconcileStateAsync();
}
