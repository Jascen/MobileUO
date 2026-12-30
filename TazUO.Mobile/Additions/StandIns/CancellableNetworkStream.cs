// MobileUO: cancelling a network read does nothing in Unity's .NET, so TazUO waited five seconds for one each time
// it disconnected, including between the login and game servers. This TcpClient hides the System one.

using System;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ClassicUO.Network
{
    internal sealed class TcpClient : System.Net.Sockets.TcpClient
    {
        private NetworkStream _stream;

        public new NetworkStream GetStream() => _stream ??= new CancellableStream(Client);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _stream?.Dispose();

            base.Dispose(disposing);
        }

        private sealed class CancellableStream : NetworkStream
        {
            public CancellableStream(System.Net.Sockets.Socket socket) : base(socket, true) { }

            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                using CancellationTokenRegistration registration = cancellationToken.Register(EndRead);

                try
                {
                    int read = await base.ReadAsync(buffer, offset, count, CancellationToken.None).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    return read;
                }
                catch (Exception e) when (cancellationToken.IsCancellationRequested && !(e is OperationCanceledException))
                {
                    throw new OperationCanceledException(cancellationToken);
                }
            }

            // TazUO only cancels a read to close the connection
            private void EndRead()
            {
                try
                {
                    Socket.Shutdown(SocketShutdown.Both);
                }
                catch (Exception e) when (e is SocketException || e is ObjectDisposedException)
                {
                    // Already closed
                }
            }
        }
    }
}
