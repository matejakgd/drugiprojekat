using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace SistemskoProjekat.Utils
{
    public class RequestQueue
    {
        private readonly Queue<HttpListenerContext> queue = new();
        private readonly object queueLock = new object();
        private readonly SemaphoreSlim queueSignal = new SemaphoreSlim(0);
        private const int MaxQueueSize = 100;

        public void Enqueue(HttpListenerContext context)
        {
            bool shouldRelease = false;

            lock (queueLock)
            {
                if (queue.Count >= MaxQueueSize)
                {
                    Logger.Log("Upozorenje: Red je pun! Odbacujem zahtev.");
                    context.Response.StatusCode = 503;
                    context.Response.Close();
                    return;
                }

                queue.Enqueue(context);
                shouldRelease = true;
            }

            if (shouldRelease)
            {
                queueSignal.Release();
            }
        }

        public async Task<HttpListenerContext> DequeueAsync(CancellationToken cancellationToken = default)
        {
            await queueSignal.WaitAsync(cancellationToken);

            lock (queueLock)
            {
                return queue.Dequeue();
            }
        }
    }
}