using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.PcDiag;

[SupportedOSPlatform("windows")]
public static class NetDiagService
{
	private static readonly string[] VirtualMarkers = new string[11]
	{
		"Radmin", "Hamachi", "Hyper-V", "VirtualBox", "VMware", "TAP-", "Tunnel", "WireGuard", "NordLynx", "ZeroTier",
		"Loopback"
	};

	public static NetAdapterInfo? CollectAdapter()
	{
		IPAddress outbound = null;
		try
		{
			using UdpClient udpClient = new UdpClient();
			udpClient.Connect("1.1.1.1", 53);
			outbound = (udpClient.Client.LocalEndPoint as IPEndPoint)?.Address;
		}
		catch
		{
		}
		NetworkInterface networkInterface = null;
		IPInterfaceProperties iPInterfaceProperties = null;
		NetworkInterface networkInterface2 = null;
		IPInterfaceProperties iPInterfaceProperties2 = null;
		NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
		foreach (NetworkInterface networkInterface3 in allNetworkInterfaces)
		{
			if (networkInterface3.OperationalStatus != OperationalStatus.Up)
			{
				continue;
			}
			NetworkInterfaceType networkInterfaceType = networkInterface3.NetworkInterfaceType;
			if ((networkInterfaceType == NetworkInterfaceType.Loopback || networkInterfaceType == NetworkInterfaceType.Tunnel) ? true : false)
			{
				continue;
			}
			IPInterfaceProperties iPProperties;
			try
			{
				iPProperties = networkInterface3.GetIPProperties();
			}
			catch
			{
				continue;
			}
			if (outbound != null && networkInterface2 == null && iPProperties.UnicastAddresses.Any((UnicastIPAddressInformation a) => a.Address.Equals(outbound)))
			{
				networkInterface2 = networkInterface3;
				iPInterfaceProperties2 = iPProperties;
				continue;
			}
			string desc = networkInterface3.Description + " " + networkInterface3.Name;
			if (!VirtualMarkers.Any((string m) => desc.Contains(m, StringComparison.OrdinalIgnoreCase)) && iPProperties.GatewayAddresses.FirstOrDefault((GatewayIPAddressInformation g) => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) != null && (networkInterface == null || (networkInterface.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && networkInterface3.NetworkInterfaceType == NetworkInterfaceType.Ethernet)))
			{
				networkInterface = networkInterface3;
				iPInterfaceProperties = iPProperties;
			}
		}
		if (networkInterface2 != null)
		{
			networkInterface = networkInterface2;
			iPInterfaceProperties = iPInterfaceProperties2;
		}
		if (networkInterface == null || iPInterfaceProperties == null)
		{
			return null;
		}
		string text;
		switch (networkInterface.NetworkInterfaceType)
		{
		case NetworkInterfaceType.Wireless80211:
			text = "WiFi";
			break;
		case NetworkInterfaceType.Ethernet:
		case NetworkInterfaceType.FastEthernetT:
		case NetworkInterfaceType.FastEthernetFx:
		case NetworkInterfaceType.GigabitEthernet:
			text = "Ethernet";
			break;
		default:
			text = "Other";
			break;
		}
		string text2 = text;
		string localIp = iPInterfaceProperties.UnicastAddresses.FirstOrDefault((UnicastIPAddressInformation u) => u.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "";
		string gateway = iPInterfaceProperties.GatewayAddresses.FirstOrDefault((GatewayIPAddressInformation g) => g.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "";
		List<string> dns = (from a in iPInterfaceProperties.DnsAddresses
			where a.AddressFamily == AddressFamily.InterNetwork
			select a.ToString()).Distinct().ToList();
		bool dhcp = false;
		try
		{
			dhcp = iPInterfaceProperties.GetIPv4Properties()?.IsDhcpEnabled ?? false;
		}
		catch
		{
		}
		long linkMbps = 0L;
		try
		{
			linkMbps = ((networkInterface.Speed > 0) ? (networkInterface.Speed / 1000000) : 0);
		}
		catch
		{
		}
		int? wifiSignalPct = null;
		string wifiRadio = null;
		string wifiBand = null;
		string wifiChannel = null;
		if (text2 == "WiFi")
		{
			try
			{
				(wifiSignalPct, wifiRadio, wifiBand, wifiChannel) = ReadWifi();
			}
			catch
			{
			}
		}
		return new NetAdapterInfo(networkInterface.Name, networkInterface.Description, text2, linkMbps, localIp, gateway, dns, dhcp, wifiSignalPct, wifiRadio, wifiBand, wifiChannel);
	}

	private static (int? signal, string? radio, string? band, string? channel) ReadWifi()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		Encoding standardOutputEncoding;
		try
		{
			standardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
		}
		catch
		{
			standardOutputEncoding = Encoding.Default;
		}
		using Process process = Process.Start(new ProcessStartInfo(PcDiagApplier.SystemToolPath("netsh"), "wlan show interfaces")
		{
			RedirectStandardOutput = true,
			StandardOutputEncoding = standardOutputEncoding,
			UseShellExecute = false,
			CreateNoWindow = true
		});
		if (process == null)
		{
			return (signal: null, radio: null, band: null, channel: null);
		}
		string output = process.StandardOutput.ReadToEnd();
		process.WaitForExit(4000);
		int? item = null;
		string text = Grab("Signal|Сигнал");
		if (text != null && int.TryParse(text.TrimEnd('%'), out var result))
		{
			item = result;
		}
		return (signal: item, radio: Grab("Radio type|Тип радио"), band: Grab("Band|Диапазон"), channel: Grab("Channel|Канал"));
		string? Grab(string keys)
		{
			Match match = Regex.Match(output, "(?im)^\\s*(?:" + keys + ")\\s*:\\s*(.+?)\\s*$");
			if (!match.Success)
			{
				return null;
			}
			return match.Groups[1].Value.Trim();
		}
	}

	public static IReadOnlyList<NetPingTarget> DefaultTargets(string? gateway)
	{
		List<NetPingTarget> list = new List<NetPingTarget>();
		if (!string.IsNullOrEmpty(gateway))
		{
			list.Add(new NetPingTarget("gateway", Loc.T("pcdiag.netTarget.router"), gateway));
		}
		list.Add(new NetPingTarget("mg-ru", "Miami Graphics | RU", "ru.miamigraphicsstorage.uk"));
		list.Add(new NetPingTarget("mg-eu", "Miami Graphics | EU", "146.103.42.63"));
		list.Add(new NetPingTarget("rockstar", "Rockstar Games", "prod.cloud.rockstargames.com"));
		list.Add(new NetPingTarget("discord", "Discord", "discord.com"));
		list.Add(new NetPingTarget("cloudflare", "Cloudflare DNS", "1.1.1.1"));
		list.Add(new NetPingTarget("google", "Google DNS", "8.8.8.8"));
		list.Add(new NetPingTarget("yandex", Loc.T("pcdiag.netTarget.yandex"), "yandex.ru"));
		return list;
	}

	public static async Task<List<NetPingResult>> PingAsync(IEnumerable<NetPingTarget> targets, int samples = 4, int timeoutMs = 1200)
	{
		return (await Task.WhenAll(targets.Select((NetPingTarget t) => PingOneAsync(t, samples, timeoutMs)).ToList())).ToList();
	}

	private static async Task<NetPingResult> PingOneAsync(NetPingTarget t, int samples, int timeoutMs)
	{
		string ip = null;
		List<double> times = new List<double>(samples);
		int lost = 0;
		using Ping ping = new Ping();
		for (int i = 0; i < samples; i++)
		{
			try
			{
				PingReply pingReply = await ping.SendPingAsync(t.Host, timeoutMs);
				if (pingReply.Status == IPStatus.Success)
				{
					if (ip == null)
					{
						ip = pingReply.Address?.ToString();
					}
					if (pingReply.Address != null && IPAddress.IsLoopback(pingReply.Address) && !IPAddress.TryParse(t.Host, out IPAddress _))
					{
						return new NetPingResult(t.Id, t.Label, t.Host, ip, Ok: false, 0.0, 0.0, 0.0, 0.0, 100);
					}
					times.Add(pingReply.RoundtripTime);
				}
				else
				{
					lost++;
				}
			}
			catch
			{
				lost++;
			}
			if (i < samples - 1)
			{
				await Task.Delay(120);
			}
		}
		if (times.Count == 0)
		{
			return new NetPingResult(t.Id, t.Label, t.Host, ip, Ok: false, 0.0, 0.0, 0.0, 0.0, 100);
		}
		double num = 0.0;
		for (int j = 1; j < times.Count; j++)
		{
			num += Math.Abs(times[j] - times[j - 1]);
		}
		if (times.Count > 1)
		{
			num /= (double)(times.Count - 1);
		}
		return new NetPingResult(t.Id, t.Label, t.Host, ip, Ok: true, Math.Round(times.Average(), 1), times.Min(), times.Max(), Math.Round(num, 1), (int)Math.Round(100.0 * (double)lost / (double)samples));
	}
}
