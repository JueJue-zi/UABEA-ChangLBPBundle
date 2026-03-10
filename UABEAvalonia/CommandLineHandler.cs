using AssetsTools.NET;
using AssetsTools.NET.Extra;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UABEAvalonia
{
    public class CommandLineHandler
    {
        public static void PrintHelp()
        {
            Console.WriteLine("UABE AVALONIA");
            Console.WriteLine("WARNING: Command line support VERY EARLY");
            Console.WriteLine("There is a high chance of stuff breaking");
            Console.WriteLine("Use at your own risk");
            Console.WriteLine("  UABEAvalonia batchexportbundle <directory>");
            Console.WriteLine("  UABEAvalonia batchimportbundle <directory>");
            Console.WriteLine("  UABEAvalonia applyemip <emip file> <directory>");
            Console.WriteLine("  UABEAvalonia modifymanifest <input_bundle> <json_file> <output_bundle>");
            Console.WriteLine("Bundle import/export arguments:");
            Console.WriteLine("  -keepnames writes out to the exact file name in the bundle.");
            Console.WriteLine("      Normally, file names are prepended with the bundle's name.");
            Console.WriteLine("      Note: these names are not compatible with batchimport.");
            Console.WriteLine("  -kd keep .decomp files. When UABEA opens compressed bundles,");
            Console.WriteLine("      they are decompressed into .decomp files. If you want to");
            Console.WriteLine("      decompress bundles, you can use this flag to keep them");
            Console.WriteLine("      without deleting them.");
            Console.WriteLine("  -fd overwrite old .decomp files.");
            Console.WriteLine("  -md decompress into memory. Doesn't write .decomp files.");
            Console.WriteLine("      -kd and -fd won't do anything with this flag set.");
        }

        private static string GetMainFileName(string[] args)
        {
            for (int i = 1; i < args.Length; i++)
            {
                if (!args[i].StartsWith("-"))
                    return args[i];
            }
            return string.Empty;
        }

        private static HashSet<string> GetFlags(string[] args)
        {
            HashSet<string> flags = new HashSet<string>();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i].StartsWith("-"))
                    flags.Add(args[i]);
            }
            return flags;
        }

        private static AssetBundleFile DecompressBundle(string file, string? decompFile)
        {
            AssetBundleFile bun = new AssetBundleFile();

            Stream fs = File.OpenRead(file);
            AssetsFileReader r = new AssetsFileReader(fs);

            bun.Read(r);
            if (bun.Header.GetCompressionType() != 0)
            {
                Stream nfs;
                if (decompFile == null)
                    nfs = new MemoryStream();
                else
                    nfs = File.Open(decompFile, FileMode.Create, FileAccess.ReadWrite);

                AssetsFileWriter w = new AssetsFileWriter(nfs);
                bun.Unpack(w);

                nfs.Position = 0;
                fs.Close();

                fs = nfs;
                r = new AssetsFileReader(fs);

                bun = new AssetBundleFile();
                bun.Read(r);
            }

            return bun;
        }

        private static string GetNextBackup(string affectedFilePath)
        {
            for (int i = 0; i < 10000; i++)
            {
                string bakName = $"{affectedFilePath}.bak{i.ToString().PadLeft(4, '0')}";
                if (!File.Exists(bakName))
                {
                    return bakName;
                }
            }

            Console.WriteLine("Too many backups, exiting for your safety.");
            return null;
        }

        private static void BatchExportBundle(string[] args)
        {
            string exportDirectory = GetMainFileName(args);
            if (!Directory.Exists(exportDirectory))
            {
                Console.WriteLine("Directory does not exist!");
                return;
            }

            HashSet<string> flags = GetFlags(args);
            foreach (string file in Directory.EnumerateFiles(exportDirectory))
            {
                string decompFile = $"{file}.decomp";

                if (flags.Contains("-md"))
                    decompFile = null;

                if (!File.Exists(file))
                {
                    Console.WriteLine($"File {file} does not exist!");
                    return;
                }

                DetectedFileType fileType = FileTypeDetector.DetectFileType(file);
                if (fileType != DetectedFileType.BundleFile)
                {
                    continue;
                }

                Console.WriteLine($"Decompressing {file}...");
                AssetBundleFile bun = DecompressBundle(file, decompFile);

                int entryCount = bun.BlockAndDirInfo.DirectoryInfos.Length;
                for (int i = 0; i < entryCount; i++)
                {
                    string name = bun.BlockAndDirInfo.DirectoryInfos[i].Name;
                    byte[] data = BundleHelper.LoadAssetDataFromBundle(bun, i);
                    string outName;
                    if (flags.Contains("-keepnames"))
                        outName = Path.Combine(exportDirectory, name);
                    else
                        outName = Path.Combine(exportDirectory, $"{Path.GetFileName(file)}_{name}");
                    Console.WriteLine($"Exporting {outName}...");
                    File.WriteAllBytes(outName, data);
                }

                bun.Close();

                if (!flags.Contains("-kd") && !flags.Contains("-md") && File.Exists(decompFile))
                    File.Delete(decompFile);

                Console.WriteLine("Done.");
            }
        }

        private static void BatchImportBundle(string[] args)
        {
            string importDirectory = GetMainFileName(args);
            if (!Directory.Exists(importDirectory))
            {
                Console.WriteLine("Directory does not exist!");
                return;
            }

            HashSet<string> flags = GetFlags(args);
            foreach (string file in Directory.EnumerateFiles(importDirectory))
            {
                string decompFile = $"{file}.decomp";

                if (flags.Contains("-md"))
                    decompFile = null;

                if (!File.Exists(file))
                {
                    Console.WriteLine($"File {file} does not exist!");
                    return;
                }

                DetectedFileType fileType = FileTypeDetector.DetectFileType(file);
                if (fileType != DetectedFileType.BundleFile)
                {
                    continue;
                }

                Console.WriteLine($"Decompressing {file} to {decompFile}...");
                AssetBundleFile bun = DecompressBundle(file, decompFile);

                List<BundleReplacer> reps = new List<BundleReplacer>();
                List<Stream> streams = new List<Stream>();

                int entryCount = bun.BlockAndDirInfo.DirectoryInfos.Length;
                for (int i = 0; i < entryCount; i++)
                {
                    string name = bun.BlockAndDirInfo.DirectoryInfos[i].Name;
                    string matchName = Path.Combine(importDirectory, $"{Path.GetFileName(file)}_{name}");

                    if (File.Exists(matchName))
                    {
                        FileStream fs = File.OpenRead(matchName);
                        long length = fs.Length;
                        reps.Add(new BundleReplacerFromStream(name, name, true, fs, 0, length));
                        streams.Add(fs);
                        Console.WriteLine($"Importing {matchName}...");
                    }
                }

                byte[] data;
                using (MemoryStream ms = new MemoryStream())
                using (AssetsFileWriter w = new AssetsFileWriter(ms))
                {
                    bun.Write(w, reps);
                    data = ms.ToArray();
                }
                Console.WriteLine($"Writing changes to {file}...");

                foreach (Stream stream in streams)
                    stream.Close();

                bun.Close();

                File.WriteAllBytes(file, data);

                if (!flags.Contains("-kd") && !flags.Contains("-md") && File.Exists(decompFile))
                    File.Delete(decompFile);

                Console.WriteLine("Done.");
            }
        }
        
        private static void ApplyEmip(string[] args)
        {
            HashSet<string> flags = GetFlags(args);
            string emipFile = args[1];
            string rootDir = args[2];

            if (!File.Exists(emipFile))
            {
                Console.WriteLine($"File {emipFile} does not exist!");
                return;
            }

            InstallerPackageFile instPkg = new InstallerPackageFile();
            FileStream fs = File.OpenRead(emipFile);
            AssetsFileReader r = new AssetsFileReader(fs);
            instPkg.Read(r, true);

            Console.WriteLine($"Installing emip...");
            Console.WriteLine($"{instPkg.modName} by {instPkg.modCreators}");
            Console.WriteLine(instPkg.modDescription);

            foreach (var affectedFile in instPkg.affectedFiles)
            {
                string affectedFileName = Path.GetFileName(affectedFile.path);
                string affectedFilePath = Path.Combine(rootDir, affectedFile.path);

                if (affectedFile.isBundle)
                {
                    string decompFile = $"{affectedFilePath}.decomp";
                    string modFile = $"{affectedFilePath}.mod";
                    string bakFile = GetNextBackup(affectedFilePath);

                    if (bakFile == null)
                        return;

                    if (flags.Contains("-md"))
                        decompFile = null;

                    Console.WriteLine($"Decompressing {affectedFileName} to {decompFile??"memory"}...");
                    AssetBundleFile bun = DecompressBundle(affectedFilePath, decompFile);
                    List<BundleReplacer> reps = new List<BundleReplacer>();

                    foreach (var rep in affectedFile.replacers)
                    {
                        var bunRep = (BundleReplacer)rep;
                        if (bunRep is BundleReplacerFromAssets)
                        {
                            string assetName = bunRep.GetOriginalEntryName();
                            var bunRepInf = BundleHelper.GetDirInfo(bun, assetName);
                            long pos = bunRepInf.Offset;
                            bunRep.Init(bun.DataReader, pos, bunRepInf.DecompressedSize);
                        }
                        reps.Add(bunRep);
                    }

                    Console.WriteLine($"Writing {modFile}...");
                    FileStream mfs = File.Open(modFile, FileMode.Create);
                    AssetsFileWriter mw = new AssetsFileWriter(mfs);
                    bun.Write(mw, reps, instPkg.addedTypes);
                    
                    mfs.Close();
                    bun.Close();

                    Console.WriteLine($"Swapping mod file...");
                    File.Move(affectedFilePath, bakFile);
                    File.Move(modFile, affectedFilePath);
                    
                    if (!flags.Contains("-kd") && !flags.Contains("-md") && File.Exists(decompFile))
                        File.Delete(decompFile);

                    Console.WriteLine($"Done.");
                }
                else
                {
                    string modFile = $"{affectedFilePath}.mod";
                    string bakFile = GetNextBackup(affectedFilePath);

                    if (bakFile == null)
                        return;

                    FileStream afs = File.OpenRead(affectedFilePath);
                    AssetsFileReader ar = new AssetsFileReader(afs);
                    AssetsFile assets = new AssetsFile();
                    assets.Read(ar);
                    List<AssetsReplacer> reps = new List<AssetsReplacer>();

                    foreach (var rep in affectedFile.replacers)
                    {
                        var assetsReplacer = (AssetsReplacer)rep;
                        reps.Add(assetsReplacer);
                    }

                    Console.WriteLine($"Writing {modFile}...");
                    FileStream mfs = File.Open(modFile, FileMode.Create);
                    AssetsFileWriter mw = new AssetsFileWriter(mfs);
                    assets.Write(mw, 0, reps, instPkg.addedTypes);

                    mfs.Close();
                    ar.Close();

                    Console.WriteLine($"Swapping mod file...");
                    File.Move(affectedFilePath, bakFile);
                    File.Move(modFile, affectedFilePath);

                    Console.WriteLine($"Done.");
                }
            }

            return;
        }

        // ========== 新增：modifymanifest命令 ==========
        
        private static void ModifyManifest(string[] args)
        {
            if (args.Length < 4)
            {
                Console.WriteLine("用法: modifymanifest <input_bundle> <json_file> <output_bundle>");
                return;
            }
            
            string inputBundle = args[1];
            string jsonFile = args[2];
            string outputBundle = args[3];
            
            if (!File.Exists(inputBundle))
            {
                Console.WriteLine($"输入bundle不存在: {inputBundle}");
                return;
            }
            
            if (!File.Exists(jsonFile))
            {
                Console.WriteLine($"JSON文件不存在: {jsonFile}");
                return;
            }
            
            AssetsManager manager = null;
            try
            {
                Console.WriteLine($"[1/5] 加载bundle: {inputBundle}");
                
                manager = new AssetsManager();
                var bundleInst = manager.LoadBundleFile(inputBundle);
                
                Console.WriteLine($"[2/5] 加载AssetsFile...");
                var assetInst = manager.LoadAssetsFileFromBundle(bundleInst, 0);
                
                if (assetInst == null)
                {
                    Console.WriteLine("无法加载AssetsFile");
                    return;
                }
                
                Console.WriteLine($"[3/5] 查找Manifest对象...");
                
                AssetFileInfo manifestInfo = null;
                foreach (var info in assetInst.file.AssetInfos)
                {
                    if (info.TypeId == 290)
                    {
                        manifestInfo = info;
                        break;
                    }
                }
                
                if (manifestInfo == null)
                {
                    Console.WriteLine("未找到AssetBundleManifest对象");
                    return;
                }
                
                Console.WriteLine($"找到Manifest (PathID={manifestInfo.PathId})");
                
                string classDataPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "classdata.tpk");
                if (File.Exists(classDataPath))
                {
                    manager.LoadClassPackage(classDataPath);
                }
                else
                {
                    Console.WriteLine("错误: 找不到classdata.tpk");
                    return;
                }
                
                string uVer = assetInst.file.Metadata.UnityVersion;
                if (uVer == "0.0.0" && bundleInst != null)
                {
                    uVer = bundleInst.file.Header.EngineVersion;
                }
                manager.LoadClassDatabaseFromPackage(uVer);
                
                var baseField = manager.GetBaseField(assetInst, manifestInfo);
                
                Console.WriteLine($"[4/5] 读取并修改JSON数据...");
                
                string jsonContent = File.ReadAllText(jsonFile);
                var manifestData = Newtonsoft.Json.JsonConvert.DeserializeObject<ManifestJsonData>(jsonContent);
                
                if (manifestData == null || manifestData.bundles == null)
                {
                    Console.WriteLine("JSON格式错误");
                    return;
                }
                
                Console.WriteLine($"JSON包含 {manifestData.bundles.Length} 个bundle");
                
                UpdateManifestBaseField(baseField, manifestData);
                
                Console.WriteLine($"[5/5] 保存bundle...");
                
                byte[] newAssetData = baseField.WriteToByteArray();
                var replacer = new AssetsReplacerFromMemory(
                    manifestInfo.PathId,
                    manifestInfo.TypeId,
                    0xFFFF,
                    newAssetData
                );
                
                byte[] modifiedAssetsData;
                using (MemoryStream ms = new MemoryStream())
                {
                    using (AssetsFileWriter w = new AssetsFileWriter(ms))
                    {
                        assetInst.file.Write(w, 0, new List<AssetsReplacer> { replacer });
                    }
                    modifiedAssetsData = ms.ToArray();
                }
                
                Console.WriteLine($"修改后AssetsFile大小: {modifiedAssetsData.Length} bytes");
                Console.WriteLine($"AssetFile名称: {assetInst.name}");
                
                string assetFileName = assetInst.name;
                
                // 先卸载assets file，释放原始流
                manager.UnloadAssetsFile(assetInst.path);
                
                byte[] finalBundleData;
                using (MemoryStream assetStream = new MemoryStream(modifiedAssetsData))
                {
                    // 确保流位置在开始处
                    assetStream.Position = 0;
                    
                    var bundleReplacer = new BundleReplacerFromStream(
                        assetFileName,
                        assetFileName,
                        true,
                        assetStream,
                        0,
                        modifiedAssetsData.Length
                    );
                    
                    Console.WriteLine($"准备写入Bundle，替换项: {assetFileName}");
                    
                    using (MemoryStream bundleMs = new MemoryStream())
                    {
                        using (AssetsFileWriter bundleWriter = new AssetsFileWriter(bundleMs))
                        {
                            bundleInst.file.Write(bundleWriter, new List<BundleReplacer> { bundleReplacer });
                        }
                        finalBundleData = bundleMs.ToArray();
                    }
                }
                
                Console.WriteLine($"最终Bundle大小: {finalBundleData.Length} bytes");
                File.WriteAllBytes(outputBundle, finalBundleData);
                
                Console.WriteLine($"计算CRC32...");
                
                uint crc32 = CalculateCRC32(outputBundle);
                // string crcFile = outputBundle + ".crc";
                // File.WriteAllText(crcFile, crc32.ToString());
                Console.WriteLine($"CRC32: {crc32}");
                
                Console.WriteLine("完成！");
                Console.WriteLine($"输出: {outputBundle}");
                Console.WriteLine($"大小: {new FileInfo(outputBundle).Length} bytes");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"错误: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }
            finally
            {
                // 确保资源被正确释放
                if (manager != null)
                {
                    manager.UnloadAll();
                }
            }
        }
        
        private static uint CalculateCRC32(string filePath)
        {
            // 使用.NET内置或第三方库
            using (FileStream fs = File.OpenRead(filePath))
            {
                // 方案1：如果有ICSharpCode.SharpZipLib
                var crc = new ICSharpCode.SharpZipLib.Checksum.Crc32();
        
                byte[] buffer = new byte[8192];
                int bytesRead;
        
                while ((bytesRead = fs.Read(buffer, 0, buffer.Length)) > 0)
                {
                    crc.Update(new ArraySegment<byte>(buffer, 0, bytesRead));
                }
        
                return (uint)crc.Value;
            }
        }

        
        private static void UpdateManifestBaseField(AssetTypeValueField baseField, ManifestJsonData data)
        {
            // 1. 构建bundle名称到索引的映射
            Dictionary<string, int> nameToIndex = new Dictionary<string, int>();
            for (int i = 0; i < data.bundles.Length; i++)
            {
                nameToIndex[data.bundles[i].name] = i;
            }
            
            // 2. 处理AssetBundleNames - 清空并重建
            var assetBundlesField = baseField["AssetBundleNames"];
            if (!assetBundlesField.IsDummy)
            {
                var arrayField = assetBundlesField["Array"];
                if (arrayField.IsDummy)
                {
                    Console.WriteLine("错误: AssetBundleNames结构不正确");
                    return;
                }
                
                // 获取pair模板
                AssetTypeTemplateField pairTemplate = null;
                foreach (var child in arrayField.TemplateField.Children)
                {
                    if (child.Name == "data")
                    {
                        pairTemplate = child;
                        break;
                    }
                }
                
                if (pairTemplate == null)
                {
                    Console.WriteLine("错误: 无法获取pair模板");
                    return;
                }
                
                arrayField.Children.Clear();
                
                // 重建数据
                for (int i = 0; i < data.bundles.Length; i++)
                {
                    AssetTypeValueField pair = ValueBuilder.DefaultValueFieldFromTemplate(pairTemplate);
                    pair["first"].AsInt = i;
                    pair["second"].AsString = data.bundles[i].name;
                    arrayField.Children.Add(pair);
                }
                
                Console.WriteLine($"重建AssetBundleNames: {data.bundles.Length} 个");
            }
            
            // 3. 处理AssetBundleInfos - 清空并重建
            var infosField = baseField["AssetBundleInfos"];
            if (!infosField.IsDummy)
            {
                var arrayField = infosField["Array"];
                if (arrayField.IsDummy)
                {
                    Console.WriteLine("错误: AssetBundleInfos结构不正确");
                    return;
                }
                
                // 获取pair模板
                AssetTypeTemplateField pairTemplate = null;
                foreach (var child in arrayField.TemplateField.Children)
                {
                    if (child.Name == "data")
                    {
                        pairTemplate = child;
                        break;
                    }
                }
                
                if (pairTemplate == null)
                {
                    Console.WriteLine("错误: 无法获取pair模板");
                    return;
                }
                
                arrayField.Children.Clear();
                
                // 重建数据
                for (int i = 0; i < data.bundles.Length; i++)
                {
                    AssetTypeValueField pair = ValueBuilder.DefaultValueFieldFromTemplate(pairTemplate);
                    pair["first"].AsInt = i;
                    
                    var bundleInfo = pair["second"];
                    
                    // 设置hash - Hash128是16个固定的bytes字段
                    var hashField = bundleInfo["AssetBundleHash"];
                    if (!hashField.IsDummy && hashField.Children.Count == 16)
                    {
                        byte[] hashBytes = HexStringToBytes(data.bundles[i].hash);
                        for (int j = 0; j < 16; j++)
                        {
                            hashField.Children[j].AsUInt = hashBytes[j];
                        }
                    }
                    
                    // 设置dependencies - 转换字符串名称为整数索引
                    var depsField = bundleInfo["AssetBundleDependencies"];
                    if (!depsField.IsDummy)
                    {
                        var depsArray = depsField["Array"];
                        if (!depsArray.IsDummy)
                        {
                            depsArray.Children.Clear();
                            
                            // 获取dependency元素的模板
                            AssetTypeTemplateField depTemplate = null;
                            foreach (var child in depsArray.TemplateField.Children)
                            {
                                if (child.Name == "data")
                                {
                                    depTemplate = child;
                                    break;
                                }
                            }
                            
                            if (depTemplate != null)
                            {
                                foreach (var depName in data.bundles[i].dependencies)
                                {
                                    if (nameToIndex.TryGetValue(depName, out int depIndex))
                                    {
                                        AssetTypeValueField depField = ValueBuilder.DefaultValueFieldFromTemplate(depTemplate);
                                        depField.AsInt = depIndex;
                                        depsArray.Children.Add(depField);
                                    }
                                }
                            }
                        }
                    }
                    
                    arrayField.Children.Add(pair);
                }
                
                Console.WriteLine($"重建AssetBundleInfos: {data.bundles.Length} 个");
            }
        }
        
        private static byte[] HexStringToBytes(string hex)
        {
            if (hex.Length != 32)
            {
                throw new ArgumentException($"Hash必须是32字符: {hex}");
            }
            
            byte[] bytes = new byte[16];
            for (int i = 0; i < 16; i++)
            {
                bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            }
            return bytes;
        }

        public class ManifestJsonData
        {
            public BundleJsonData[] bundles { get; set; }
        }

        public class BundleJsonData
        {
            public string name { get; set; }
            public string hash { get; set; }
            public string[] dependencies { get; set; }
        }

        public static void CLHMain(string[] args)
        {
            if (args.Length < 2)
            {
                PrintHelp();
                return;
            }
            
            string command = args[0];

            if (command == "batchexportbundle")
            {
                BatchExportBundle(args);
            }
            else if (command == "batchimportbundle")
            {
                BatchImportBundle(args);
            }
            else if (command == "applyemip")
            {
                ApplyEmip(args);
            }
            else if (command == "modifymanifest")
            {
                ModifyManifest(args);
            }
        }
    }
}