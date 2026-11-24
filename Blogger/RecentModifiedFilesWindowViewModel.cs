using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using WinDiskBlogger;

namespace Blogger
{
    internal class RecentModifiedFilesWindowViewModel
    {
        public List<RecentFileInfo> RecentFiles { get; set; }

        public RecentModifiedFilesWindowViewModel() { }

        public void OpenFile(RecentFileInfo item)
        {
            try
            {
                // 1. 如果是本地路径，先检查文件是否存在
                if (File.Exists(item.FilePath) == false)
                {
                    throw new FileNotFoundException("找不到指定的文件。", item.FilePath);
                }

                // 2. 根据操作系统执行不同的启动指令
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    // Windows 下必须设置 UseShellExecute 为 true 才能调用默认程序
                    Process.Start(new ProcessStartInfo(item.FilePath) { UseShellExecute = true });
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    Process.Start("xdg-open", item.FilePath);
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                {
                    Process.Start("open", item.FilePath);
                }
                else
                {
                    throw new PlatformNotSupportedException("不支持当前操作系统。");
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                // 常见场景：用户电脑上没有安装能打开该后缀名的软件
                MessageBox.Show($"无法打开文件：没有关联的应用程序。错误信息: {ex.Message}");
            }
            catch (Exception ex)
            {
                // 其他未知错误（权限不足、路径非法等）
                MessageBox.Show($"打开文件时发生异常: {ex.Message}");
            }
        }
    }
}
