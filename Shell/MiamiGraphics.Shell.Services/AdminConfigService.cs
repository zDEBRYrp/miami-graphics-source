using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace MiamiGraphics.Shell.Services;

public sealed class AdminConfigService : IAdminConfigService
{
	private const string FileName = "admin-config.bin";

	private readonly string _filePath;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = false
	};

	public AdminConfigService()
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics");
		Directory.CreateDirectory(text);
		_filePath = Path.Combine(text, "admin-config.bin");
	}

	public Task<AdminConfig> GetAsync()
	{
		return Task.FromResult(WithoutSecrets(LoadConfig()));
	}

	private static AdminConfig WithoutSecrets(AdminConfig cfg)
	{
		return cfg with
		{
			R2AccessKey = "",
			R2SecretKey = "",
			SupabaseServiceKey = "",
			AdminApiToken = ""
		};
	}

	private AdminConfig LoadConfig()
	{
		if (!File.Exists(_filePath))
		{
			return AdminConfig.Default;
		}
		try
		{
			byte[] bytes = ProtectedData.Unprotect(File.ReadAllBytes(_filePath), null, DataProtectionScope.CurrentUser);
			return JsonSerializer.Deserialize<AdminConfig>(Encoding.UTF8.GetString(bytes), Json) ?? AdminConfig.Default;
		}
		catch
		{
			return AdminConfig.Default;
		}
	}

	public Task SaveAsync(AdminConfig config)
	{
		AdminConfig adminConfig = LoadConfig();
		config = config with
		{
			R2AccessKey = adminConfig.R2AccessKey,
			R2SecretKey = adminConfig.R2SecretKey,
			SupabaseServiceKey = adminConfig.SupabaseServiceKey,
			AdminApiToken = adminConfig.AdminApiToken
		};
		string s = JsonSerializer.Serialize(config, Json);
		byte[] bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(s), null, DataProtectionScope.CurrentUser);
		File.WriteAllBytes(_filePath, bytes);
		return Task.CompletedTask;
	}
}
