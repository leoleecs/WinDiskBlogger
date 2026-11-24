using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
namespace Blogger;
public readonly record struct RecentFileInfo(string FilePath, DateTime LastWriteTime,string Display);

public static class FastRecentFilesFinder
{
    private const int DefaultTopCount = 30;

    /// <summary>
    /// 获取多个文件夹中最近被修改的前 N 个文件（默认 30 个）。
    /// </summary>
    /// <param name="folders">绝对路径文件夹集合</param>
    /// <param name="topCount">返回的文件数量，默认 30</param>
    /// <param name="useUtc">是否使用 UTC 时间（跨时区或高频比较建议 true）</param>
    /// <param name="includeSubdirectories">是否递归子目录</param>
    /// <returns>按修改时间从新到旧排序的文件及修改时间列表</returns>
    public static List<RecentFileInfo> GetMostRecentlyModifiedFiles(
        IEnumerable<string> folders,
        int topCount = DefaultTopCount,
        bool useUtc = false,
        bool includeSubdirectories = true)
    {
        if (folders is null)
            throw new ArgumentNullException(nameof(folders));
        if (topCount <= 0)
            return new List<RecentFileInfo>();

        // 去重并过滤空路径或不存在的目录
        string[] validFolders = folders
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => Path.GetFullPath(p.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(Directory.Exists)
            .ToArray();

        if (validFolders.Length == 0)
            return new List<RecentFileInfo>();

        var perFolderTops = new List<RecentFileInfo>[validFolders.Length];

        // 多个文件夹并行扫描，每个文件夹各自维护一个 Top-K 最小堆
        Parallel.For(0, validFolders.Length, i =>
        {
            perFolderTops[i] = ScanSingleFolderTopK(
                validFolders[i],
                topCount,
                useUtc,
                includeSubdirectories);
        });

        // 合并各文件夹的 Top-K 结果，再次取全局 Top-K
        var globalHeap = new PriorityQueue<RecentFileInfo, DateTime>(topCount + 1);
        foreach (var folderList in perFolderTops)
        {
            foreach (var item in folderList)
            {
                PushTopK(globalHeap, item, topCount);
            }
        }

        return DrainDescending(globalHeap);
    }

    private static List<RecentFileInfo> ScanSingleFolderTopK(
        string rootFolder,
        int topCount,
        bool useUtc,
        bool includeSubdirectories)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = includeSubdirectories,
            // 遇到无权限访问或被占用的目录/文件时跳过，避免整个扫描中断
            IgnoreInaccessible = true,
            // 跳过重解析点（如符号链接/挂载点），防止循环引用或跨盘意外扫描
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        // 最小堆：优先级为 LastWriteTime（越旧的时间越小，位于堆顶，方便淘汰最旧的）
        var minHeap = new PriorityQueue<RecentFileInfo, DateTime>(topCount + 1);

        foreach (string filePath in Directory.EnumerateFiles(rootFolder, "*", options))
        {
            if (filePath.EndsWith(".order"))
            {
                continue;
            }

            DateTime writeTime;
            try
            {
                writeTime = useUtc
                    ? File.GetLastWriteTimeUtc(filePath)
                    : File.GetLastWriteTime(filePath);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            // 过滤无效/不存在文件返回的 1601 基准时间
            if (writeTime.Year <= 1601)
                continue;

            PushTopK(minHeap, new RecentFileInfo(filePath, writeTime, filePath), topCount);
        }

        return DrainDescending(minHeap);
    }

    private static void PushTopK(
        PriorityQueue<RecentFileInfo, DateTime> minHeap,
        RecentFileInfo candidate,
        int topCount)
    {
        if (minHeap.Count < topCount)
        {
            minHeap.Enqueue(candidate, candidate.LastWriteTime);
            return;
        }

        // 堆顶是当前 Top-K 中“最旧”的一条；只有比它更新才替换
        if (minHeap.TryPeek(out _, out DateTime oldestInTopK) &&
            candidate.LastWriteTime > oldestInTopK)
        {
            minHeap.Dequeue();
            minHeap.Enqueue(candidate, candidate.LastWriteTime);
        }
    }

    private static List<RecentFileInfo> DrainDescending(PriorityQueue<RecentFileInfo, DateTime> minHeap)
    {
        var result = new RecentFileInfo[minHeap.Count];
        for (int i = result.Length - 1; i >= 0; i--)
        {
            result[i] = minHeap.Dequeue();
        }
        return result.ToList();
    }
}