using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Infinigame.Core;
using UnityEngine;

namespace Infinigame
{
    sealed class NearbyDiscovery : IDisposable
    {
        const string Service = "_infinigame._tcp.local";
        static readonly IPEndPoint multicast = new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353);
        readonly Dictionary<string, (string address, float expires)> offers = new Dictionary<string, (string, float)>();
        public IEnumerable<(string name, string address)> Offers => offers.OrderBy(x => x.Key).Take(8).Select(x => (x.Key, x.Value.address));
        public string Error { get; private set; }
        public static IPAddress[] Addresses() => NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork).Distinct().ToArray();
        readonly string name;
        float next;
        UdpClient udp;
#if (UNITY_STANDALONE_OSX || UNITY_IOS) && !UNITY_EDITOR
#if UNITY_IOS
        const string Library = "__Internal";
#else
        const string Library = "InfinigameVoice";
#endif
        [DllImport(Library)] static extern void InfinigameNearbyStart(string name, int port);
        [DllImport(Library)] static extern void InfinigameNearbyStop();
        [DllImport(Library)] static extern IntPtr InfinigameNearbyList();
#endif
        public NearbyDiscovery(string advertise = null)
        {
            name = advertise;
#if (UNITY_STANDALONE_OSX || UNITY_IOS) && !UNITY_EDITOR
            InfinigameNearbyStart(name ?? "", name == null ? 0 : NearbyLink.DefaultPort);
#else
            try
            {
                udp = new UdpClient(AddressFamily.InterNetwork);
                udp.ExclusiveAddressUse = false;
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, 5353));
                udp.JoinMulticastGroup(multicast.Address);
                udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
            }
            catch (SocketException) { Dispose(); Error = "Discovery unavailable. Join by address."; }
#endif
        }

        public void Poll()
        {
            float now = Time.unscaledTime;
#if (UNITY_STANDALONE_OSX || UNITY_IOS) && !UNITY_EDITOR
            if (now < next) return;
            next = now + 0.5f;
            offers.Clear();
            foreach (string line in (Marshal.PtrToStringAnsi(InfinigameNearbyList()) ?? "").Split('\n'))
            {
                string[] fields = line.Split('\t');
                if (fields.Length == 2) offers[fields[0]] = (fields[1], now);
                else if (line.Length > 0) Error = line;
            }
#else
            if (udp == null) return;
            try
            {
                if (now >= next)
                {
                    Emit(name == null ? null : name);
                    next = now + 3;
                    foreach (var key in offers.Where(o => o.Value.expires < now).Select(o => o.Key).ToArray()) offers.Remove(key);
                }
                for (int i = 0; i < 20 && udp.Available > 0; i++)
                {
                    IPEndPoint source = null;
                    var packet = udp.Receive(ref source);
                    if (packet.Length < 12) continue;
                    try { Read(packet, source, now); }
                    catch (InvalidDataException) { }
                    catch (IndexOutOfRangeException) { }
                    catch (ArgumentOutOfRangeException) { }
                }
            }
            catch (SocketException) { Error = "Discovery unavailable. Join by address."; }
#endif
        }

        static int Word(byte[] data, ref int at) => data[at++] * 256 + data[at++];
        static string DnsName(byte[] data, ref int at)
        {
            var labels = new List<string>();
            int cursor = at, end = -1;
            for (int i = 0; i < 32; i++)
            {
                int length = data[cursor++];
                if (length == 0) { at = end < 0 ? cursor : end; return string.Join(".", labels); }
                if ((length & 192) == 192)
                {
                    if (end < 0) end = cursor + 1;
                    cursor = (length & 63) * 256 + data[cursor]; continue;
                }
                if (length > 63 || cursor + length > data.Length) break;
                labels.Add(Encoding.UTF8.GetString(data, cursor, length)); cursor += length;
            }
            throw new InvalidDataException();
        }
        void Read(byte[] packet, IPEndPoint source, float now)
        {
            int header = 4, at = 12;
            int questions = Word(packet, ref header);
            int records = Word(packet, ref header) + Word(packet, ref header) + Word(packet, ref header);
            for (int q = 0; q < questions; q++)
            {
                string owner = DnsName(packet, ref at);
                at += 4;
                if (name != null && (packet[2] & 128) == 0 && (owner == Service || owner == name + "." + Service)) Emit(name);
            }
            for (int n = 0; name == null && n < records; n++)
            {
                string owner = DnsName(packet, ref at);
                int type = Word(packet, ref at);
                at += 4; int ttl = Word(packet, ref at);
                int length = Word(packet, ref at), start = at; at += length;
                if (at > packet.Length) break;
                if (owner != Service || type != 12) continue;
                string full = DnsName(packet, ref start);
                if (!full.EndsWith("." + Service, StringComparison.OrdinalIgnoreCase)) continue;
                string title = full.Substring(0, full.Length - Service.Length - 1);
                if (ttl == 0) offers.Remove(title);
                else if (offers.Count < 64 || offers.ContainsKey(title)) offers[title] = (source.Address.ToString(), now + Math.Min(120, ttl));
            }
        }
        void Emit(string title, int ttl = 10)
        {
            var data = new List<byte>(256);
            void U16(int n) { data.Add((byte)(n >> 8)); data.Add((byte)n); }
            void Name(string dns)
            {
                foreach (var label in dns.Split('.'))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(label);
                    data.Add((byte)bytes.Length); data.AddRange(bytes);
                }
                data.Add(0);
            }
            void Record(string owner, int type, Action write)
            {
                Name(owner); U16(type); U16(1); U16(0); U16(ttl);
                int at = data.Count; U16(0); write();
                int length = data.Count - at - 2; data[at] = (byte)(length >> 8); data[at + 1] = (byte)length;
            }
            U16(0); U16(title == null ? 0 : 0x8400);
            var addresses = title == null ? Array.Empty<IPAddress>() : Addresses();
            U16(title == null ? 1 : 0); U16(title == null ? 0 : 3 + addresses.Length); U16(0); U16(0);
            if (title == null) { Name(Service); U16(12); U16(1); }
            else
            {
                string instance = title + "." + Service, target = System.Net.Dns.GetHostName().Split('.')[0] + ".local";
                Record(Service, 12, () => Name(instance));
                Record(instance, 33, () => { U16(0); U16(0); U16(NearbyLink.DefaultPort); Name(target); });
                Record(instance, 16, () => data.Add(0));
                foreach (var address in addresses) Record(target, 1, () => data.AddRange(address.GetAddressBytes()));
            }
            udp.Send(data.ToArray(), data.Count, multicast);
        }
        public void Dispose()
        {
#if (UNITY_STANDALONE_OSX || UNITY_IOS) && !UNITY_EDITOR
            InfinigameNearbyStop();
#else
            if (name != null && udp != null) try { Emit(name, 0); } catch (SocketException) { }
            udp?.Close(); udp = null;
#endif
        }
    }
}
