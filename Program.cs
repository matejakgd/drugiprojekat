using System;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SistemskoProjekat.Services;
using SistemskoProjekat.Utils;

namespace SistemskoProjekat
{
    internal class Program
    {
        private const string url = "http://localhost:5050/";
        private const int workerTaskCount = 5;

        static async Task Main(string[] args)
        {
            Logger.Log("Pokretanje Web servera");

            using var cts = new CancellationTokenSource();
            HttpListener listener = new HttpListener();
            Console.CancelKeyPress += (sender, e) =>
            {
                Logger.Log("Zaustavljanje servera");
                cts.Cancel();
                listener.Stop();
                listener.Close();
                Logger.Log("Server uspesno ugasen");
                Environment.Exit(0);
            };

            RequestQueue requestQueue = new RequestQueue();
            CacheService cacheService = new CacheService();
            ApiService apiService = new ApiService();

            Task[] workers = new Task[workerTaskCount];
            for (int i = 0; i < workerTaskCount; i++)
            {
                int index = i;
                workers[i] = Task.Run(() => WorkerLoopAsync(requestQueue, cacheService, apiService, index + 1, cts.Token));
            }

            listener.Prefixes.Add(url);

            try
            {
                listener.Start();
                Logger.Log($"Server slusa na {url}");
                Logger.Log("Primer poziva: http://localhost:5050/?q=sunflowers");

                while (true)
                {
                    HttpListenerContext context = await listener.GetContextAsync();

                    if (context.Request.Url != null && context.Request.Url.AbsolutePath.Contains("favicon.ico"))
                    {
                        context.Response.StatusCode = 404;
                        context.Response.Close();
                        continue;
                    }

                    string query = context.Request.Url?.Query ?? "";
                    Logger.Log($"Primljen HTTP zahtev: {query}");

                    requestQueue.Enqueue(context);
                }
            }
            catch(HttpListenerException) when (!listener.IsListening)
            {
                return;
            }
            catch (Exception e)
            {
                Logger.Log($"Greska: {e.Message}");
            }
        }

        static async Task WorkerLoopAsync(RequestQueue queue, CacheService cache, ApiService api, int workerId, CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await queue.DequeueAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                
                try
                {
                    string? searchQuery = context.Request.QueryString["q"];
                    string responseBody;

                    if (string.IsNullOrWhiteSpace(searchQuery))
                    {
                        responseBody = "<h1>Greska</h1><p>Nije prosledjen parametar za pretragu. Pokusajte: ?q=sunflowers</p>";
                    }
                    else
                    {
                        responseBody = await cache.GetOrFetchAsync(searchQuery!, () => api.FetchArtworksHtmlAsync(searchQuery!));
                    }

                    byte[] buffer = Encoding.UTF8.GetBytes(responseBody);
                    context.Response.ContentType = "text/html; charset=utf-8";
                    context.Response.ContentLength64 = buffer.Length;
                    await context.Response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
                }
                catch (Exception ex)
                {
                    Logger.Log($"Greska pri obradi zahteva: {ex.Message}");
                }
                finally
                {
                    context.Response.OutputStream.Close();
                    context.Response.Close();
                }
            }
        }
    }
}