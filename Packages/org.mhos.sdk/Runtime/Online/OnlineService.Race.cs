using System;

namespace MHK.Online
{
    public sealed partial class OnlineService
    {
        /// <summary>Sends a message that gets no answer. Returns false when not connected.</summary>
        internal static bool Notify(ushort type, Action<WireWriter> body)
        {
            var s = Instance;
            var c = s != null && s.state >= OnlineState.Connected ? s.connection : null;
            return c != null && c.IsOpen && c.Notify(type, body);
        }

        /// <summary>Host name or IP address of the server, null if its address is not valid.</summary>
        internal static string EndpointHost => Instance != null && instance.endpoint != null ? instance.endpoint.Host : null;
    }
}
