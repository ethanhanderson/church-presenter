using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace ChurchPresenter.Data;

/// <summary>What a device on the network may do. Each one can also do what the ones before it can. The library has the names.</summary>
public enum RemoteRole { See, Show, Edit }

/// <summary>A phone, a controller or a program that can connect. Only the device has its key; the library has what the key is checked with.</summary>
public sealed record RemoteDevice(string Name, RemoteRole May, string KeyHash, DateTime Added);

/// <summary>A phone that asks to connect. The phone and the computer show the same code, so the operator sees that it is this phone.</summary>
public sealed class PairRequest(string name, string from)
{
    public string Name { get; } = name;
    /// <summary>The address of the phone.</summary>
    public string From { get; } = from;
    public string Code { get; } = RandomNumberGenerator.GetInt32(10000).ToString("0000", System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>What the phone asks with until it has a key. Nobody else knows it.</summary>
    internal string Ticket { get; } = Remote.NewKey();
    internal bool IsAnswered { get; set; }
    /// <summary>The new key, until the phone has taken it; null when the operator refused.</summary>
    internal string? Key { get; set; }
}

/// <summary>
/// The remote control over the network: whether it is on, who can reach it, and which devices have a key. Off until the user turns it
/// on, and the choices are for this computer only. No command of an agent or of a device changes them. UI thread, but for
/// <see cref="Find"/>; <see cref="Commands.RemoteServer"/> has the connection.
/// </summary>
public static class Remote
{
    public const int UsualPort = 5480;
    public const string Page = "Settings > Remote control";

    public static bool IsOn { get; private set; }
    /// <summary>True when other devices of the local network can connect, false for programs of this computer only.</summary>
    public static bool IsOnNetwork { get; private set; }
    public static int Port { get; private set; } = UsualPort;
    // The server looks for a key on its own threads, so a change makes a new list.
    static volatile RemoteDevice[] _devices = [];
    public static IReadOnlyList<RemoteDevice> Devices => _devices;
    /// <summary>Why nobody can connect although it is on; empty when all is well.</summary>
    public static string Problem { get; private set; } = "";

    public static event Action? Changed;

    public static void Turn(bool on) { IsOn = on; if (!on) Problem = ""; Changed?.Invoke(); }
    public static void Reach(bool network) { IsOnNetwork = network; Changed?.Invoke(); }
    public static void UsePort(int port) { Port = port; Changed?.Invoke(); }
    internal static void Report(string problem) { if (Problem == problem) return; Problem = problem; Changed?.Invoke(); }

    // ---- Devices ----
    static readonly ConcurrentDictionary<string, DateTime> _seen = new();

    /// <summary>When the device last asked for something, since the app started.</summary>
    public static DateTime? LastSeen(RemoteDevice d) => _seen.TryGetValue(d.KeyHash, out var at) ? at : null;

    internal static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_');
    // The key is 192 random bits, so nobody finds it from a plain hash.
    static string HashOf(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    /// <summary>Adds a device and returns its key. The key is not kept, so this is the only time that it can be shown.</summary>
    public static string Add(string name, RemoteRole may)
    {
        var key = NewKey();
        name = name.Trim() is { Length: > 0 } given ? given : "Device";
        var free = name;
        for (int n = 2; _devices.Any(d => d.Name.Equals(free, StringComparison.OrdinalIgnoreCase)); n++) free = $"{name} ({n})";
        _devices = [.. _devices, new(free, may, HashOf(key), DateTime.Now)];
        Changed?.Invoke();
        return key;
    }

    public static void Allow(RemoteDevice device, RemoteRole may)
    {
        _devices = _devices.Select(d => d.KeyHash == device.KeyHash ? d with { May = may } : d).ToArray();
        Changed?.Invoke();
    }

    /// <summary>Takes the key away. Ensures: the next request of the device is refused, also one that waits now.</summary>
    public static void Remove(RemoteDevice device)
    {
        _devices = _devices.Where(d => d.KeyHash != device.KeyHash).ToArray();
        _seen.TryRemove(device.KeyHash, out _);
        Changed?.Invoke();
    }

    /// <summary>The device with this key; null when there is none. Any thread.</summary>
    internal static RemoteDevice? Find(string key)
    {
        var hash = Encoding.ASCII.GetBytes(HashOf(key));
        var found = _devices.FirstOrDefault(d => CryptographicOperations.FixedTimeEquals(hash, Encoding.ASCII.GetBytes(d.KeyHash)));
        if (found is not null) _seen[found.KeyHash] = DateTime.Now;
        return found;
    }

    // ---- A phone that asks ----
    static PairRequest? _asking;
    /// <summary>True while the user waits for a phone in the settings. At any other time nobody can ask.</summary>
    public static bool IsWaiting { get; private set; }
    /// <summary>The phone that waits for an answer.</summary>
    public static PairRequest? Asking => _asking is { IsAnswered: false } ? _asking : null;
    public static event Action? AskingChanged;

    /// <summary>Lets phones ask from now on, or no longer. A phone that was allowed can still take its key.</summary>
    public static void Wait(bool on)
    {
        IsWaiting = on;
        if (!on && Asking is not null) _asking = null;
        AskingChanged?.Invoke();
    }

    /// <summary>A phone asks. Null when another one waits for its answer, so that nobody can push a phone away. Requires: <see cref="IsWaiting"/>.</summary>
    internal static PairRequest? Ask(string name, string from)
    {
        if (Asking is { } other && other.From != from) return null;
        name = new string([.. name.Where(c => !char.IsControl(c))]).Trim();
        _asking = new(name.Length == 0 ? "Phone" : name.Length > 40 ? name[..40] : name, from);
        AskingChanged?.Invoke();
        return _asking;
    }

    /// <summary>The request with this ticket, while the phone waits for its answer or has not taken its key.</summary>
    internal static PairRequest? RequestOf(string ticket) =>
        _asking is { } a && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a.Ticket), Encoding.UTF8.GetBytes(ticket)) ? a : null;

    internal static void Forget(PairRequest request) { if (_asking == request) _asking = null; }

    /// <summary>The answer of the operator. Null refuses.</summary>
    public static void Answer(PairRequest request, RemoteRole? may)
    {
        if (request.IsAnswered) return;
        request.IsAnswered = true;
        if (may is { } role) request.Key = Add(request.Name, role);
        AskingChanged?.Invoke();
    }

    // ---- The library ----
    /// <summary>Computer is where the choices were made. A library that comes to another computer must not open that one to the network.</summary>
    internal sealed record Setting(bool On, bool Network, int Port, RemoteDevice[] Devices, string Computer);

    internal static Setting Now
    {
        get => new(IsOn, IsOnNetwork, Port, _devices, Environment.MachineName);
        set
        {
            bool here = value.Computer == Environment.MachineName;
            (IsOn, IsOnNetwork, Port, _devices, Problem) = (here && value.On, here && value.Network, value.Port is > 0 and < 65536 ? value.Port : UsualPort, here ? value.Devices ?? [] : [], "");
            Changed?.Invoke();
        }
    }

    internal static Setting Usual => new(false, false, UsualPort, [], Environment.MachineName);
}
