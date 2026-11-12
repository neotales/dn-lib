namespace Neotales.Dapper;

/// <summary>Configures command execution for a <see cref="DapperUnitOfWork"/>.</summary>
public sealed class DapperUnitOfWorkOptions
{
    /// <summary>Gets the maximum execution time applied to commands created by the unit of work.</summary>
    public TimeSpan CommandTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Validates the timeout and rounds it up to whole seconds.</summary>
    /// <returns>A positive command timeout in seconds.</returns>
    internal int GetCommandTimeoutSeconds()
    {
        if (this.CommandTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(this.CommandTimeout), "Command timeout must be positive.");

        return checked((int)Math.Ceiling(this.CommandTimeout.TotalSeconds));
    }
}
