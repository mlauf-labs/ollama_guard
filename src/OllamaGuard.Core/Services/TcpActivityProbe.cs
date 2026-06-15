using System.Net.NetworkInformation;
using OllamaGuard.Abstractions;

namespace OllamaGuard.Services;

/// <summary>
/// Detects active Ollama traffic by counting established TCP connections on its port. The listening
/// socket is in the <c>Listen</c> state (not <c>Established</c>), so only real client connections
/// (e.g. an in-flight generation streamed to saga-core) count. No process is spawned.
/// </summary>
public sealed class TcpActivityProbe : IActivityProbe
{
    public bool IsBusy(int port)
    {
        try
        {
            TcpConnectionInformation[] connections =
                IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections();

            foreach (TcpConnectionInformation c in connections)
            {
                if (c.LocalEndPoint.Port == port && c.State == TcpState.Established)
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception)
        {
            // If we cannot read the connection table, assume idle rather than pinning the PC awake.
            return false;
        }
    }
}
