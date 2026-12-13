using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using Atomtick.Configuration;
using CommunityToolkit.Mvvm.Input;
using GongSolutions.Wpf.DragDrop;
using WinDiskBlogger;

namespace Blogger
{
    public partial class MainWindowViewModel : IDropTarget
    {
        private readonly List<string> _folders;
        private readonly OrderManager _orderManager;
        private readonly PrimitiveConfigSource _configSource;

        public MainWindowViewModel(OrderManager orderManager)
        {
            _configSource = Application.Current.Properties["configs"] as PrimitiveConfigSource;
            _orderManager = orderManager;
            _assembly = Assembly.GetExecutingAssembly();

            var folders = _configSource
                .RootNodes.Single(x => x.Name == "Folders")
                .ConfigItems.Select(x => x.Path);
            _folders = new List<string>(8);
            foreach (var folder in folders)
            {
                _folders.Add(_configSource.Read(_configSource.Select(folder)).ToString());
            }

            TreeRoots = new ObservableCollection<ObservableFileSystemItem>();
            Build();

            OpenInExplorerCommand = new RelayCommand<ObservableFileSystemItem>(OpenInExplorer);
            RenameCommand = new RelayCommand<ObservableFileSystemItem>(Rename);
        }

        private void Rename(ObservableFileSystemItem item)
        {

        }

        private void OpenInExplorer(ObservableFileSystemItem item)
        {
            if (item.Type == ItemType.File)
                Process.Start("explorer.exe", Path.GetDirectoryName(item.FullPath));
            else if (item.Type == ItemType.Folder)
                Process.Start("explorer.exe", item.FullPath);
        }

        #region Commands
        public RelayCommand<ObservableFileSystemItem> OpenInExplorerCommand { get; }
        public RelayCommand<ObservableFileSystemItem> RenameCommand { get; }
        #endregion

        public ObservableCollection<NavItem> NavItems { get; set; }

        public ObservableCollection<ObservableFileSystemItem> TreeRoots { get; private set; }

        #region Build

        private void Build()
        {
            foreach (var folder in _folders)
            {
                TreeRoots.Add(BuildTree(folder));
            }
        }

        private ObservableFileSystemItem BuildTree(string rootDirectory)
        {
            if (Directory.Exists(rootDirectory))
            {
                var root = new ObservableFileSystemItem
                {
                    Name = System.IO.Path.GetFileName(rootDirectory),
                    FullPath = rootDirectory,
                    Type = ItemType.Folder,
                    IsExpanded = true,
                };

                BuildDirectoryTree(root);
                return root;
            }
            return null;
        }

        private async void BuildDirectoryTree(ObservableFileSystemItem root)
        {
            try
            {
                var orderInfo = await _orderManager.LoadOrder(root.FullPath);

                var dirs = Directory.GetDirectories(root.FullPath).Select(x => Path.GetFileName(x));
                var files = Directory
                    .GetFiles(root.FullPath)
                    .Select(x => Path.GetFileName(x))
                    .Where(x => IsIgnored(x) == false && x != OrderManager.ORDER_FILE_NAME);

                var items = dirs.Concat(files).ToList();
                items.Sort(
                    (x, y) =>
                    {
                        bool xRet = orderInfo.TryGetValue(x, out var xOrder);
                        bool yRet = orderInfo.TryGetValue(y, out var yOrder);

                        if (xRet && yRet)
                        {
                            return xOrder - yOrder;
                        }
                        else if (xRet == false && yRet)
                        {
                            return -1;
                        }
                        else if (xRet && yRet == false)
                        {
                            return 1;
                        }
                        else
                        {
                            return string.Compare(x, y, true);
                        }
                    }
                );

                foreach (var item in items)
                {
                    if (dirs.Contains(item)) // 如果是文件夹
                    {
                        var newItem = new ObservableFileSystemItem
                        {
                            Name = item,
                            FullPath = Path.Combine(root.FullPath, item),
                            Type = ItemType.Folder,
                            Parent = root,
                        };
                        root.Items.Add(newItem);
                    }
                    else if (files.Contains(item)) // 如果是文件
                    {
                        var newItem = new ObservableFileSystemItem
                        {
                            Name = item,
                            FullPath = Path.Combine(root.FullPath, item),
                            Type = ItemType.File,
                            Parent = root,
                        };
                        root.Items.Add(newItem);
                    }
                }

                foreach (var dir in root.Items.Where(x => x.Type == ItemType.Folder))
                {
                    BuildDirectoryTree(dir); // 递归构建子目录树
                }
            }
            catch (UnauthorizedAccessException)
            {
                // 处理访问被拒绝的情况（例如系统文件夹）
            }
        }

        #endregion

        public string[] Extensions => [".txt", ".docx", ".xlsx", ".pdf", ".md", ".zip", ".rar"];

        private bool IsIgnored(string fileName)
        {
            return false;
            if (
                Extensions.Any(x =>
                    x.Equals(Path.GetExtension(fileName), StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                return false;
            }
            return true;
        }

        public void Reload()
        {
            TreeRoots.Clear();
            Build();
        }


        public  string TrimStartRoot(string fullPath)
        {
            foreach (var folder in _folders)
            {
                if (fullPath.StartsWith(folder))
                {
                    return fullPath.Substring(folder.Length).TrimStart(Path.DirectorySeparatorChar);
                }
            }
            return fullPath;
        }

        public void GetRecentFiles()
        {
            var recentFiles = FastRecentFilesFinder.GetMostRecentlyModifiedFiles(
                _folders,
                topCount: 30,
                useUtc: false,
                includeSubdirectories: true
            );

            var vm = new RecentModifiedFilesWindowViewModel();
            vm.RecentFiles = recentFiles.Select(x => new RecentFileInfo(x.FilePath, x.LastWriteTime, TrimStartRoot(x.FilePath))).ToList();
            var recentFilesWindow = new RecentModifiedFilesWindow();
            recentFilesWindow.DataContext = vm;
            recentFilesWindow.ShowDialog();
        }

        public void ChooseNewFolder()
        {
            var dialog = new Ookii.Dialogs.Wpf.VistaFolderBrowserDialog();
            if (
                dialog.ShowDialog() == true
                && string.IsNullOrWhiteSpace(dialog.SelectedPath) == false
            )
            {
                BuildTree(dialog.SelectedPath);
            }
        }

        void IDropTarget.DragOver(IDropInfo dropInfo)
        {
            // 如果不写这两行，鼠标会显示禁止图标，且无法触发拖动视觉效果
            dropInfo.DropTargetAdorner = DropTargetAdorners.Insert;
            dropInfo.Effects = DragDropEffects.Move;
        }

        ObservableFileSystemItem FindRoot(ObservableFileSystemItem fileSystemItem)
        {
            while (fileSystemItem.Parent != null)
            {
                fileSystemItem = fileSystemItem.Parent;
            }
            return fileSystemItem;
        }

        void IDropTarget.Drop(IDropInfo dropInfo)
        {
            var sourceItem = dropInfo.Data as ObservableFileSystemItem;
            var targetItem = dropInfo.TargetItem as ObservableFileSystemItem;
            if (sourceItem == targetItem)
            {
                return;
            }

            if (
                sourceItem != null
                && targetItem != null
                && !TreeRoots.Contains(sourceItem)
                && !TreeRoots.Contains(targetItem)
            )
            {
                // 必须是同一个文件夹内排序文件
                if (
                    string.Compare(
                        System.IO.Path.GetDirectoryName(sourceItem.FullPath),
                        System.IO.Path.GetDirectoryName(targetItem.FullPath),
                        true
                    ) == 0
                )
                {
                    //
                    var success = FindParent(sourceItem, FindRoot(sourceItem), out var parent);
                    if (success && parent != null)
                    {
                        int index = dropInfo.InsertIndex;
                        if (index == parent.Items.Count())
                        {
                            index = index - 1;
                        }
                        parent.Items.Move(parent.Items.IndexOf(sourceItem), index);
                        _orderManager.SaveOrder(parent.FullPath, parent.Items.Select(x => x.Name));
                    }
                }

                //else if (sourceItem.Type == ItemType.Folder && targetItem.Type == ItemType.Folder)
                //{
                //    // 只能在同一层级内排序文件夹
                //    if (string.Compare(System.IO.Path.GetDirectoryName(sourceItem.FullPath), System.IO.Path.GetDirectoryName(targetItem.FullPath), true) == 0)
                //    {
                //        var success = FindParent(sourceItem, TreeRoots[0], out var parent);
                //        if (success && parent != null)
                //        {
                //            parent.Items.Move(parent.Items.IndexOf(sourceItem), dropInfo.InsertIndex);
                //            try
                //            {
                //                ChangeDirectoryName(parent.Items);
                //            }
                //            catch
                //            {
                //                MessageBox.Show($"文件夹被占用，无法排序。请关闭相关程序后重试。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                //                return;
                //            }
                //        }
                //    }
                //}
            }
        }

        public void RestartApp()
        {
            string exepath = Path.Combine(AppContext.BaseDirectory, "Blogger.exe");
            Process.Start(exepath);
            Application.Current.Shutdown();
        }

        public void Shutdown()
        {
            Application.Current.Shutdown();
        }

        public void OpenFile(ObservableFileSystemItem item)
        {
            if (item.Type == ItemType.File && string.IsNullOrWhiteSpace(item.FullPath) == false)
            {
                try
                {
                    // 1. 如果是本地路径，先检查文件是否存在
                    if (File.Exists(item.FullPath) == false)
                    {
                        throw new FileNotFoundException("找不到指定的文件。", item.FullPath);
                    }

                    // 2. 根据操作系统执行不同的启动指令
                    if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    {
                        // Windows 下必须设置 UseShellExecute 为 true 才能调用默认程序
                        Process.Start(
                            new ProcessStartInfo(item.FullPath) { UseShellExecute = true }
                        );
                    }
                    else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                    {
                        Process.Start("xdg-open", item.FullPath);
                    }
                    else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                    {
                        Process.Start("open", item.FullPath);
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

        private bool CanChangeFileName(ObservableCollection<ObservableFileSystemItem> items)
        {
            try
            {
                for (var i = 0; i < items.Count; i++)
                {
                    if (items[i].Type == ItemType.File)
                        File.Open(
                                items[i].FullPath,
                                FileMode.Open,
                                FileAccess.ReadWrite,
                                FileShare.None
                            )
                            .Close();
                }
            }
            catch
            {
                return false;
            }
            return true;
        }

        private bool FindParent(
            ObservableFileSystemItem itemToFind,
            ObservableFileSystemItem root,
            out ObservableFileSystemItem parent
        )
        {
            if (root == itemToFind)
            {
                parent = null;
                return true;
            }
            foreach (var item in root.Items)
            {
                if (item == itemToFind)
                {
                    parent = root;
                    return true;
                }
            }
            foreach (var item in root.Items)
            {
                if (FindParent(itemToFind, item, out var target))
                {
                    parent = target;
                    return true;
                }
            }

            parent = null;
            return false;
        }
    }
}
