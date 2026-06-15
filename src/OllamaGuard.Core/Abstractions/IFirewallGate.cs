namespace OllamaGuard.Abstractions;

/// <summary>
/// Gates network access to Ollama via a Windows firewall block rule. Because changing firewall
/// rules needs admin rights, the Windows implementation triggers pre-registered elevated scheduled
/// tasks (see scripts/setup.ps1) so the app itself can run unprivileged.
/// </summary>
public interface IFirewallGate
{
    /// <summary>True if the supporting scheduled tasks exist (setup.ps1 has been run).</summary>
    bool IsConfigured();

    /// <summary>Blocks inbound access on the Ollama port (no new network requests get through).</summary>
    void Block();

    /// <summary>Removes the block, restoring network access.</summary>
    void Unblock();
}
