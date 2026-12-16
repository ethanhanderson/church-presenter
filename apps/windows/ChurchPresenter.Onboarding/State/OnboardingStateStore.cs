using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChurchPresenter.Onboarding.State;

/// <summary>File store for <c>MachineState/Onboarding.json</c>.</summary>
/// <param name="machineStateDirectory">Returns the MachineState folder; read on each call.</param>
public sealed class OnboardingStateStore(Func<string> machineStateDirectory) : IOnboardingStateStore
{
    /// <summary>The file name under MachineState.</summary>
    public const string FileName = "Onboarding.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly Func<string> _machineStateDirectory = machineStateDirectory ?? throw new ArgumentNullException(nameof(machineStateDirectory));

    /// <inheritdoc />
    public async Task<OnboardingState?> ReadAsync(CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(_machineStateDirectory(), FileName);
        try
        {
            if (!File.Exists(path))
                return null;

            var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<OnboardingState>(json, JsonOptions);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // An unreadable file reads as "no state". The file stays so the user can inspect it.
            return null;
        }
    }

    /// <inheritdoc />
    public Task WriteAsync(OnboardingState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        return WriteCoreAsync(state, cancellationToken);
    }

    private async Task WriteCoreAsync(OnboardingState state, CancellationToken cancellationToken)
    {
        var directory = _machineStateDirectory();
        Directory.CreateDirectory(directory);
        var final = Path.Combine(directory, FileName);
        var temp = final + ".tmp";
        var json = JsonSerializer.Serialize(state, JsonOptions);
        await File.WriteAllTextAsync(temp, json, cancellationToken).ConfigureAwait(false);
        File.Move(temp, final, overwrite: true);
    }
}
