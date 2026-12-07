namespace rans0m
{
    public static class Cleanup
    {
        private static readonly object _lock = new();

        /// <summary>
        /// Removes every trace RANS0M leaves on the system: gold coin files, the drawer temp folder,
        /// the file type registrations and their icons, the wallpaper and the cursor.
        /// </summary>
        public static void FullCleanup()
        {
            lock (_lock)
            {
                try { GoldCoinManager.DeleteAllCoins(); } catch { }
                try { FileTypeRegister.UnregisterAll(); } catch { }
                try { WallpaperUpdater.RestoreWallpaper(); } catch { }
                try { CursorUpdater.RestoreCursor(); } catch { }
            }
        }
    }
}
