using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace rans0m
{
    public static class CoinValues
    {
        public static readonly Dictionary<int, int> ExtensionValues = new()
        {
            { 1, 10 },
            { 2, 50 },
            { 3, 100 },
            { 4, 150 },
            { 5, 200 },
            { 6, 500 } // Honeypot
        };

        public static int GetWeightedExtension()
        {
            int roll = Global.rng.Next(100);
            return roll switch
            {
                < 40 => 1,  // 40% chance
                < 70 => 2,  // 30% chance
                < 85 => 3,  // 15% chance
                < 93 => 4,  // 8% chance
                _ => 5      // 7% chance
            };
        }

        public static int GetValue(int extension) => ExtensionValues.GetValueOrDefault(extension, 10);
    }

    /// <summary>
    /// Replaces Windows DPAPI (ProtectedData): AES-GCM with a random per-user key kept in
    /// ~/.local/state/rans0m/coin.key (mode 600), so coins can't be forged or copied from another account.
    /// </summary>
    internal static class CoinCrypto
    {
        private static byte[]? _key;
        private static readonly object _lock = new();

        private static byte[] Key
        {
            get
            {
                lock (_lock)
                {
                    if (_key != null) return _key;
                    string file = Path.Combine(Paths.StateDir, "coin.key");
                    try
                    {
                        if (File.Exists(file))
                        {
                            byte[] k = File.ReadAllBytes(file);
                            if (k.Length == 32) return _key = k;
                        }
                    }
                    catch { }

                    _key = RandomNumberGenerator.GetBytes(32);
                    Paths.EnsurePrivateDir(Paths.StateDir);
                    File.WriteAllBytes(file, _key);
                    if (!OperatingSystem.IsWindows())
                        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    return _key;
                }
            }
        }

        public static byte[] Protect(byte[] plain)
        {
            byte[] nonce = RandomNumberGenerator.GetBytes(12);
            byte[] tag = new byte[16];
            byte[] cipher = new byte[plain.Length];
            using (AesGcm aes = new AesGcm(Key, 16)) aes.Encrypt(nonce, plain, cipher, tag);
            return nonce.Concat(tag).Concat(cipher).ToArray();
        }

        public static byte[] Unprotect(byte[] data)
        {
            if (data.Length < 28) throw new CryptographicException("too short");
            byte[] plain = new byte[data.Length - 28];
            using (AesGcm aes = new AesGcm(Key, 16))
                aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain);
            return plain;
        }
    }

    public static class GoldCoinManager
    {
        // Should make this configurable
        private static List<string> targetFolders => new List<string>()
        {
            Paths.UserDir("DESKTOP", "Desktop"),
            Paths.UserDir("DOCUMENTS", "Documents"),
            Paths.UserDir("PICTURES", "Pictures"),
            Paths.UserDir("MUSIC", "Music"),
            Paths.UserDir("VIDEOS", "Videos"),
            Paths.UserDir("DOWNLOAD", "Downloads"),
        }.Where(d => d != Paths.Home).Distinct().ToList(); // Unset XDG dirs point at $HOME, skip those

        public static string temporaryFolderPath => Path.Combine(Path.GetTempPath(), "RansomDrawers");

        /// <summary>
        /// Generate coins, chooses method based on config
        /// </summary>
        public static int GenerateCoins()
        {
            return Config.UseDrawerMode ? GenerateFolderDrawerCoins() : GenerateScatteredCoins();
        }

        // ----------------- SCATTERED MODE -----------------

        /// <summary>
        /// Scatters coins randomly across user folders
        /// </summary>
        private static int GenerateScatteredCoins()
        {
            List<string> folders = targetFolders.Where(Directory.Exists).ToList();
            if (folders.Count == 0) return GenerateFolderDrawerCoins(); // Nowhere to hide coins, use drawers instead

            int targetGold = (int)(Config.RansomAmount * 1.2);
            int generatedGold = 0;
            List<string> createdPaths = new List<string>();

            // Gold Coins
            int maxAttempts = 500;
            int attempts = 0;
            while (generatedGold < targetGold && attempts < maxAttempts)
            {
                attempts++;
                try
                {
                    string targetDir = GetRandomLocationInTree(folders[Global.rng.Next(folders.Count)]);

                    int extension = CoinValues.GetWeightedExtension(); // 1-5 only
                    int coinValue = CoinValues.GetValue(extension);

                    string? coinFile = CreateCoinFile(targetDir, extension);
                    if (coinFile != null)
                    {
                        createdPaths.Add(coinFile);
                        generatedGold += coinValue;
                    }
                }
                catch { }
            }

            // Honeypot
            if (Global.rng.NextDouble() < Config.HoneypotChance / 100.0)
            {
                try
                {
                    string? coinFile = CreateCoinFile(GetRandomLocationInTree(folders[Global.rng.Next(folders.Count)]), 6);
                    if (coinFile != null) createdPaths.Add(coinFile);
                }
                catch { }
            }

            // Crucifix
            if (Global.rng.NextDouble() < Config.CrucChance / 100.0)
            {
                try
                {
                    string? crucifixFile = CreateCrucifixFile(GetRandomLocationInTree(folders[Global.rng.Next(folders.Count)]));
                    if (crucifixFile != null) createdPaths.Add(crucifixFile);
                }
                catch { }
            }

            AppendCoins(createdPaths);
            return generatedGold;
        }

        private static int GetBalancedMaxSubfolderDepth() => Math.Clamp(2 + Config.InfectionDuration / 45, 2, 8);

        /// <returns>A random existing folder in the tree, starting from the root.
        /// Hidden folders (.git, .cache...) and symlinks are skipped.</returns>
        private static string GetRandomLocationInTree(string root)
        {
            List<string> chain = new List<string> { root };
            int depth = Global.rng.Next(GetBalancedMaxSubfolderDepth() + 1);

            string current = root;
            for (int i = 0; i < depth; i++)
            {
                try
                {
                    string[] subDirs = Directory.GetDirectories(current)
                        .Where(d =>
                        {
                            DirectoryInfo info = new DirectoryInfo(d);
                            return !info.Name.StartsWith('.') && info.LinkTarget == null;
                        })
                        .ToArray();
                    if (subDirs.Length == 0) break;
                    current = subDirs[Global.rng.Next(subDirs.Length)];
                    chain.Add(current);
                }
                catch { break; }
            }

            return chain[Global.rng.Next(chain.Count)];
        }

        // ---------------- FOLDER DRAWER MODE ----------------

        private const double AverageCoinValue = 60;

        private static (int drawerCount, int itemsPerDrawer) GetBalancedDrawerLayout()
        {
            int targetGold = (int)(Config.RansomAmount * 1.2);

            int slotsForGold = (int)Math.Ceiling(targetGold / AverageCoinValue * 1.5);
            int slotsForDuration = Config.InfectionDuration / 2;

            int totalSlots = Math.Max(slotsForGold, slotsForDuration);

            int itemsPerDrawer = Math.Clamp((int)Math.Round(Math.Sqrt(totalSlots)), 3, 8);
            int drawerCount = Math.Max(1, (int)Math.Ceiling((double)totalSlots / itemsPerDrawer));

            return (drawerCount, itemsPerDrawer);
        }

        private static string GenerateRandomFolderName() => Guid.NewGuid().ToString("N").Substring(0, 8);

        /// <summary>
        /// Creates a temporary folder structure
        /// </summary>
        private static int GenerateFolderDrawerCoins()
        {
            int targetGold = (int)(Config.RansomAmount * 1.2);
            int generatedGold = 0;
            List<string> createdPaths = new List<string>();
            List<string> allDirs = new List<string>(); // Every drawer/item/subfolder dir made this pass

            try
            {
                if (Directory.Exists(temporaryFolderPath))
                    Directory.Delete(temporaryFolderPath, true);

                Directory.CreateDirectory(temporaryFolderPath);

                (int drawerCount, int itemsPerDrawer) = GetBalancedDrawerLayout();

                // Coins and drawers
                for (int drawer = 0; drawer < drawerCount && generatedGold < targetGold; drawer++)
                {
                    string drawerPath = Path.Combine(temporaryFolderPath, GenerateRandomFolderName());
                    Directory.CreateDirectory(drawerPath);
                    allDirs.Add(drawerPath);

                    for (int item = 0; item < itemsPerDrawer && generatedGold < targetGold; item++)
                    {
                        string itemPath = Path.Combine(drawerPath, GenerateRandomFolderName());
                        Directory.CreateDirectory(itemPath);

                        List<string> pathLevels = new List<string> { drawerPath, itemPath };

                        // Randomly add more nesting (50% chance)
                        if (Global.rng.Next(100) < 50)
                        {
                            string subfolderPath = Path.Combine(itemPath, GenerateRandomFolderName());
                            Directory.CreateDirectory(subfolderPath);
                            pathLevels.Add(subfolderPath);
                        }

                        allDirs.AddRange(pathLevels.Skip(1)); // drawerPath already added above

                        string coinDir = pathLevels[Global.rng.Next(pathLevels.Count)];

                        int extension = CoinValues.GetWeightedExtension();
                        int coinValue = CoinValues.GetValue(extension);

                        string? coinFile = CreateCoinFile(coinDir, extension);
                        if (coinFile != null)
                        {
                            createdPaths.Add(coinFile);
                            generatedGold += coinValue;
                        }
                    }
                }

                // Honeypot
                if (allDirs.Count > 0 && Global.rng.NextDouble() < Config.HoneypotChance / 100.0)
                {
                    try
                    {
                        string? coinFile = CreateCoinFile(allDirs[Global.rng.Next(allDirs.Count)], 6);
                        if (coinFile != null) createdPaths.Add(coinFile);
                    }
                    catch { }
                }

                // Crucifix
                if (allDirs.Count > 0 && Global.rng.NextDouble() < Config.CrucChance / 100.0)
                {
                    try
                    {
                        string? crucifixFile = CreateCrucifixFile(allDirs[Global.rng.Next(allDirs.Count)]);
                        if (crucifixFile != null) createdPaths.Add(crucifixFile);
                    }
                    catch { }
                }

                AppendCoins(createdPaths);

                // Opens the drawers in the default file manager
                if (OperatingSystem.IsLinux()) Shell.Launch("xdg-open", temporaryFolderPath);
            }
            catch { }

            return generatedGold;
        }

        // ------------------- COMMON HELPERS -------------------

        private static byte[] NewPayload()
        {
            Dictionary<string, string> payload = new Dictionary<string, string>
            {
                { "RANSOM_COIN", Guid.NewGuid().ToString("N") }
            };
            return CoinCrypto.Protect(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload)));
        }

        /// <summary>
        /// Creates a single encrypted coin file and returns its path
        /// </summary>
        private static string? CreateCoinFile(string directory, int extension)
        {
            try
            {
                string fullPath = Path.Combine(directory, $"{Guid.NewGuid():N}.gold{extension}");
                File.WriteAllBytes(fullPath, NewPayload());
                return fullPath;
            }
            catch { return null; }
        }

        private static string? CreateCrucifixFile(string directory)
        {
            try
            {
                string fullPath = Path.Combine(directory, $"{Guid.NewGuid():N}.crucifix");
                File.WriteAllBytes(fullPath, NewPayload());
                return fullPath;
            }
            catch { return null; }
        }

        /// <summary>
        /// Decrypts a coin file and returns its contents
        /// </summary>
        public static Dictionary<string, string>? DecryptCoinFile(string filePath)
        {
            try
            {
                if (new FileInfo(filePath).Length > 4096) return null;
                byte[] decrypted = CoinCrypto.Unprotect(File.ReadAllBytes(filePath));
                return JsonSerializer.Deserialize<Dictionary<string, string>>(Encoding.UTF8.GetString(decrypted));
            }
            catch { return null; }
        }

        /// <summary>
        /// Deletes all coins and cleans up
        /// </summary>
        public static void DeleteAllCoins()
        {
            StateData state = State.Load();

            foreach (string path in state.GoldCoins)
            {
                try
                {
                    // Only ever delete our own files
                    string ext = Path.GetExtension(path);
                    if (ext.StartsWith(".gold") || ext == ".crucifix") File.Delete(path);
                }
                catch { }
            }

            // Clean up temporary folder if using drawer mode
            try
            {
                if (Directory.Exists(temporaryFolderPath))
                    Directory.Delete(temporaryFolderPath, true);
            }
            catch { }

            if (state.GoldCoins.Count > 0 || state.GoldDirectories.Count > 0)
            {
                State.Update(s =>
                {
                    s.GoldCoins.Clear();
                    s.GoldDirectories.Clear();
                });
            }
        }

        private static void AppendCoins(List<string> newPaths)
        {
            State.Update(s => s.GoldCoins.AddRange(newPaths));
        }
    }
}
