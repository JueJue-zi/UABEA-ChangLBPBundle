using AssetsTools.NET;
using AssetsTools.NET.Extra;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UABEAvalonia
{
    // 完整重建版本的UpdateManifestBaseField
    public class CommandLineHandlerRebuild
    {
        public static void UpdateManifestBaseField_Rebuild(AssetTypeValueField baseField, ManifestJsonData data, string logFile)
        {
            File.AppendAllText(logFile, $"[UpdateManifestBaseField_Rebuild] 开始清空重建, bundles数量: {data.bundles.Length}\n");
            
            // 1. 构建bundle名称到索引的映射
            Dictionary<string, int> nameToIndex = new Dictionary<string, int>();
            for (int i = 0; i < data.bundles.Length; i++)
            {
                nameToIndex[data.bundles[i].name] = i;
            }
            File.AppendAllText(logFile, $"构建了{nameToIndex.Count}个bundle的索引映射\n");
            
            // 2. 处理AssetBundleNames - 清空并重建
            var assetBundlesField = baseField["AssetBundleNames"];
            if (!assetBundlesField.IsDummy)
            {
                var arrayField = assetBundlesField["Array"];
                if (arrayField.IsDummy)
                {
                    File.AppendAllText(logFile, $"错误: AssetBundleNames.Array是Dummy\n");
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
                    File.AppendAllText(logFile, $"错误: 无法找到data模板\n");
                    Console.WriteLine("错误: 无法获取pair模板");
                    return;
                }
                
                File.AppendAllText(logFile, $"清空AssetBundleNames旧数据...当前{arrayField.Children.Count}个元素\n");
                
                // 清空所有子元素
                arrayField.Children.Clear();
                
                // 重建数据
                for (int i = 0; i < data.bundles.Length; i++)
                {
                    AssetTypeValueField pair = ValueBuilder.DefaultValueFieldFromTemplate(pairTemplate);
                    pair["first"].AsInt = i;  // 索引
                    pair["second"].AsString = data.bundles[i].name;  // bundle名称
                    arrayField.Children.Add(pair);
                }
                
                File.AppendAllText(logFile, $"重建AssetBundleNames完成: {data.bundles.Length} 个\n");
                Console.WriteLine($"重建AssetBundleNames: {data.bundles.Length} 个");
            }
            
            // 3. 处理AssetBundleInfos - 清空并重建
            var infosField = baseField["AssetBundleInfos"];
            if (!infosField.IsDummy)
            {
                var arrayField = infosField["Array"];
                if (arrayField.IsDummy)
                {
                    File.AppendAllText(logFile, $"错误: AssetBundleInfos.Array是Dummy\n");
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
                    File.AppendAllText(logFile, $"错误: 无法找到AssetBundleInfos data模板\n");
                    Console.WriteLine("错误: 无法获取pair模板");
                    return;
                }
                
                File.AppendAllText(logFile, $"清空AssetBundleInfos旧数据...\n");
                
                // 清空所有子元素
                arrayField.Children.Clear();
                
                // 重建数据
                for (int i = 0; i < data.bundles.Length; i++)
                {
                    AssetTypeValueField pair = ValueBuilder.DefaultValueFieldFromTemplate(pairTemplate);
                    
                    // 设置key (索引)
                    pair["first"].AsInt = i;
                    
                    // 设置value (BundleInfo结构)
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
                        File.AppendAllText(logFile, $"  [{i}] hash已设置\n");
                    }
                    
                    // 设置dependencies - 转换字符串名称为整数索引
                    var depsField = bundleInfo["AssetBundleDependencies"];
                    if (!depsField.IsDummy)
                    {
                        var depsArray = depsField["Array"];
                        if (!depsArray.IsDummy)
                        {
                            // 清空dependencies数组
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
                                // 添加依赖（转换为索引）
                                foreach (var depName in data.bundles[i].dependencies)
                                {
                                    if (nameToIndex.TryGetValue(depName, out int depIndex))
                                    {
                                        AssetTypeValueField depField = ValueBuilder.DefaultValueFieldFromTemplate(depTemplate);
                                        depField.AsInt = depIndex;  // 依赖是整数索引
                                        depsArray.Children.Add(depField);
                                    }
                                    else
                                    {
                                        File.AppendAllText(logFile, $"  [{i}] 警告: 找不到dependency: {depName}\n");
                                    }
                                }
                                File.AppendAllText(logFile, $"  [{i}] dependencies已设置{data.bundles[i].dependencies.Length}个\n");
                            }
                        }
                    }
                    
                    arrayField.Children.Add(pair);
                }
                
                File.AppendAllText(logFile, $"重建AssetBundleInfos完成: {data.bundles.Length} 个\n");
                Console.WriteLine($"重建AssetBundleInfos: {data.bundles.Length} 个");
            }
            
            File.AppendAllText(logFile, $"[UpdateManifestBaseField_Rebuild] 重建完成\n");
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
}