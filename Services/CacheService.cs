using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SistemskoProjekat.Utils;

namespace SistemskoProjekat.Services
{
    public class CacheService
    {
        private class CacheItem
        {
            public string Data { get; set; } = string.Empty;
            public DateTime LastAccessed { get; set; }
        }

        private readonly Dictionary<string, CacheItem> cache = new();
        private readonly ConcurrentDictionary<string, Task<string>> inProgress = new();
        private readonly ReaderWriterLockSlim cacheLock = new();
        private const int MaxCacheSize = 50;

        public async Task<string> GetOrFetchAsync(string key, Func<Task<string>> fetchLogic)
        {
            cacheLock.EnterReadLock();
            try
            {
                if (cache.TryGetValue(key, out CacheItem? item))
                {
                    item.LastAccessed = DateTime.Now;
                    Logger.Log($"CACHE HIT -> '{key}' (podatak preuzet iz kesa)");
                    return item.Data;
                }
            }
            finally
            {
                cacheLock.ExitReadLock();
            }

            bool isLeader = false;
            Task<string> fetchTask = inProgress.GetOrAdd(key, _ =>
            {
                isLeader = true;
                return FetchAndCacheAsync(key, fetchLogic);
            });

            if (!isLeader)
            {
                Logger.Log($"CACHE STAMPEDE -> '{key}' (ceka da nit koja je preuzela zadatak zavrsi)");
            }

            try
            {
                return await fetchTask;
            }
            finally
            {
                inProgress.TryRemove(key, out _);
            }
        }

        private async Task<string> FetchAndCacheAsync(string key, Func<Task<string>> fetchLogic)
        {
            Logger.Log($"CACHE MISS -> '{key}' (nit preuzima zadatak dohvatanja)");
            string result;

            Task<string> fetchTask = fetchLogic();
            _ = fetchTask.ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    Logger.Log($"FETCH COMPLETE -> '{key}'");
                }
                else if (t.IsCanceled)
                {
                    Logger.Log($"FETCH CANCELLED -> '{key}'");
                }
                else if (t.IsFaulted)
                {
                    Logger.Log($"FETCH FAILED -> '{key}' : {t.Exception?.GetBaseException().Message}");
                }
            }, TaskContinuationOptions.ExecuteSynchronously);

            try
            {
                result = await fetchTask;
            }
            catch (Exception ex)
            {
                result = $"Greska: {ex.Message}";
            }

            bool lockTaken = cacheLock.TryEnterWriteLock(5000);
            try
            {
                if (!lockTaken)
                {
                    Logger.Log($"CACHE WRITE TIMEOUT -> '{key}'");
                    return result ?? "Greska";
                }

                if (cache.Count >= MaxCacheSize)
                {
                    string? lruKey = null;
                    DateTime oldestAccess = DateTime.MaxValue;

                    foreach (var entry in cache)
                    {
                        if (entry.Value.LastAccessed < oldestAccess)
                        {
                            oldestAccess = entry.Value.LastAccessed;
                            lruKey = entry.Key;
                        }
                    }

                    if (lruKey is not null)
                    {
                        cache.Remove(lruKey);
                        Logger.Log($"CACHE EVICTION -> Uklonjen '{lruKey}' (LRU najstariji)");
                    }
                }

                cache[key] = new CacheItem
                {
                    Data = result ?? "Greska",
                    LastAccessed = DateTime.Now
                };
            }
            finally
            {
                if (lockTaken)
                {
                    cacheLock.ExitWriteLock();
                }
            }

            return result ?? "Greska";
        }
    }
}