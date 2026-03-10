# UABEA添加modifymanifest命令 - 需求文档

## 📋 需求概述

**目标**：在UABEA中添加`modifymanifest`命令，用于修改AssetBundle中的AssetBundleManifest对象数据。

**原因**：
- Unity从LBP迁移到SBP后，需要生成包含SBP数据的主manifest bundle
- 运行时代码使用`AssetBundleManifest`类型（Unity原生），必须保持兼容
- 反射方案不可行（AssetBundleManifest是Native类型，无C#字段）
- 需要通过二进制修改bundle来更新Manifest数据

---

## 📝 修改清单

### 文件：CommandLineHandler.cs

#### 修改1：更新PrintHelp方法（第20行附近）

**位置**：第20行，Console.WriteLine("  UABEAvalonia applyemip ..."); 之后

**添加**：
```csharp
Console.WriteLine("  UABEAvalonia modifymanifest <input_bundle> <json_file> <output_bundle>");
```

**原因**：在帮助信息中显示新命令的用法

---

#### 修改2：更新CLHMain方法（第371行附近）

**位置**：第368-370行的 `else if (command == "applyemip")` 之后

**添加**：
```csharp
else if (command == "modifymanifest")
{
    ModifyManifest(args);
}
```

**原因**：添加命令路由，当用户输入modifymanifest命令时调用对应方法

---

#### 修改3：添加ModifyManifest方法（第372行，文件末尾类内）

**位置**：CLHMain方法之后，类的结束括号之前

**添加完整方法**（约150行）：

```csharp
private static void ModifyManifest(string[] args)
{
    // 参数: modifymanifest <input_bundle> <json_file> <output_bundle>
    if (args.Length < 4)
    {
        Console.WriteLine("用法: modifymanifest <input_bundle> <json_file> <output_bundle>");
        return;
    }
    
    string inputBundle = args[1];
    string jsonFile = args[2];
    string outputBundle = args[3];
    
    // 1. 检查文件
    if (!File.Exists(inputBundle))
    {
        Console.WriteLine($"❌ 输入bundle不存在: {inputBundle}");
        return;
    }
    
    if (!File.Exists(jsonFile))
    {
        Console.WriteLine($"❌ JSON文件不存在: {jsonFile}");
        return;
    }
    
    try
    {
        Console.WriteLine($"[1/5] 加载bundle: {inputBundle}");
        
        // 2. 加载bundle
        var manager = new AssetsManager();
        var bundleInst = manager.LoadBundleFile(inputBundle);
        
        if (bundleInst == null)
        {
            Console.WriteLine("❌ 无法加载bundle");
            return;
        }
        
        // 3. 加载第一个AssetsFile
        var assetInst = manager.LoadAssetsFileFromBundle(bundleInst, 0);
        
        if (assetInst == null)
        {
            Console.WriteLine("❌ 无法加载AssetsFile");
            return;
        }
        
        Console.WriteLine($"[2/5] 查找Manifest对象...");
        
        // 4. 查找AssetBundleManifest对象（ClassID=290）
        AssetFileInfo manifestInfo = null;
        foreach (var info in assetInst.file.AssetInfos)
        {
            if (info.TypeId == 290) // AssetBundleManifest
            {
                manifestInfo = info;
                break;
            }
        }
        
        if (manifestInfo == null)
        {
            Console.WriteLine("❌ 未找到AssetBundleManifest对象");
            return;
        }
        
        Console.WriteLine($"✅ 找到Manifest (PathID={manifestInfo.PathId})");
        
        // 5. 读取Manifest的BaseField
        var baseField = manager.GetBaseField(assetInst, manifestInfo);
        
        Console.WriteLine($"[3/5] 读取JSON数据: {jsonFile}");
        
        // 6. 读取JSON数据
        string jsonContent = File.ReadAllText(jsonFile);
        var manifestData = System.Text.Json.JsonSerializer.Deserialize<ManifestJsonData>(jsonContent);
        
        if (manifestData == null || manifestData.bundles == null)
        {
            Console.WriteLine("❌ JSON格式错误");
            return;
        }
        
        Console.WriteLine($"✅ JSON包含 {manifestData.bundles.Length} 个bundle");
        
        Console.WriteLine($"[4/5] 修改Manifest数据...");
        
        // 7. 修改Manifest的BaseField
        UpdateManifestBaseField(baseField, manifestData);
        
        Console.WriteLine($"[5/5] 保存bundle: {outputBundle}");
        
        // 8. 创建Replacer
        byte[] newAssetData = baseField.WriteToByteArray();
        var replacer = new AssetsReplacerFromMemory(
            manifestInfo.PathId,
            manifestInfo.TypeId,
            0xFFFF, // MonoScriptIndex
            newAssetData
        );
        
        // 9. 写入新bundle
        using (var writer = new AssetsFileWriter(outputBundle))
        {
            assetInst.file.Write(writer, 0, new List<AssetsReplacer> { replacer });
        }
        
        Console.WriteLine("✅ 完成！");
        Console.WriteLine($"输出: {outputBundle}");
        Console.WriteLine($"大小: {new FileInfo(outputBundle).Length} bytes");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"❌ 异常: {ex.Message}");
        Console.WriteLine(ex.StackTrace);
    }
}
```

**原因**：核心方法，实现bundle加载、Manifest查找、数据修改、保存的完整流程

---

#### 修改4：添加UpdateManifestBaseField方法

**位置**：ModifyManifest方法之后

**添加完整方法**（约70行）：

```csharp
private static void UpdateManifestBaseField(AssetTypeValueField baseField, ManifestJsonData data)
{
    // 1. 修改 m_AssetBundles 数组
    var assetBundlesField = baseField["m_AssetBundles"];
    if (!assetBundlesField.IsDummy)
    {
        assetBundlesField.Children.Clear();
        
        foreach (var bundle in data.bundles)
        {
            var nameValue = ValueBuilder.DefaultValueFieldFromArrayTemplate(assetBundlesField);
            nameValue.AsString = bundle.name;
            assetBundlesField.Children.Add(nameValue);
        }
        
        Console.WriteLine($"✅ 更新m_AssetBundles: {data.bundles.Length} 个");
    }
    
    // 2. 修改 m_AssetBundleInfos 数组
    var infosField = baseField["m_AssetBundleInfos"];
    if (!infosField.IsDummy)
    {
        infosField.Children.Clear();
        
        foreach (var bundle in data.bundles)
        {
            // 创建InfoPair结构
            var pairValue = ValueBuilder.DefaultValueFieldFromArrayTemplate(infosField);
            
            // first: bundle name
            pairValue["first"].AsString = bundle.name;
            
            // second: BundleInfo结构
            var infoValue = pairValue["second"];
            infoValue["m_AssetBundleName"].AsString = bundle.name;
            
            // Hash: hex字符串 → byte[16]
            byte[] hashBytes = HexStringToBytes(bundle.hash);
            var hashArray = infoValue["m_AssetBundleHash"];
            hashArray.Children.Clear();
            for (int i = 0; i < hashBytes.Length; i++)
            {
                var byteValue = ValueBuilder.DefaultValueFieldFromArrayTemplate(hashArray);
                byteValue.AsByte = hashBytes[i];
                hashArray.Children.Add(byteValue);
            }
            
            // Dependencies
            var depsArray = infoValue["m_AssetBundleDependencies"];
            depsArray.Children.Clear();
            foreach (var dep in bundle.dependencies)
            {
                var depValue = ValueBuilder.DefaultValueFieldFromArrayTemplate(depsArray);
                depValue.AsString = dep;
                depsArray.Children.Add(depValue);
            }
            
            infosField.Children.Add(pairValue);
        }
        
        Console.WriteLine($"✅ 更新m_AssetBundleInfos: {data.bundles.Length} 个");
    }
}
```

**原因**：具体的Manifest字段修改逻辑，更新bundle列表、hash、依赖关系

---

#### 修改5：添加HexStringToBytes辅助方法

**位置**：UpdateManifestBaseField方法之后

**添加**：
```csharp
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
```

**原因**：将Hash128的hex字符串格式转换为16字节数组

---

#### 修改6：添加JSON数据类

**位置**：HexStringToBytes方法之后，CommandLineHandler类内

**添加**：
```csharp
// JSON数据类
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
```

**原因**：定义JSON反序列化的数据结构，用于接收外部输入的Manifest数据

---

## 📊 修改汇总

| 修改项 | 类型 | 行数 | 位置 |
|-------|------|------|------|
| PrintHelp | 修改 | +1行 | 第20行附近 |
| CLHMain | 修改 | +4行 | 第371行附近 |
| ModifyManifest | 新增 | ~150行 | 第372行开始 |
| UpdateManifestBaseField | 新增 | ~70行 | ModifyManifest后 |
| HexStringToBytes | 新增 | ~15行 | UpdateManifestBaseField后 |
| JSON数据类 | 新增 | ~15行 | HexStringToBytes后 |
| **总计** | - | **~255行** | - |

---

## 🎯 JSON输入格式

```json
{
  "bundles": [
    {
      "name": "ui.mainmenu",
      "hash": "d7a8fbb307d7883e35b7e8e5c8e8f8a9d7a8fbb307d7883e35b7e8e5c8e8f8a9",
      "dependencies": ["ui.common", "shader.mobile"]
    }
  ]
}
```

**字段说明**：
- `name`: bundle名称（string）
- `hash`: Hash128的32位hex字符串（Unity的Hash128.ToString()格式）
- `dependencies`: 依赖的bundle名称数组（string[]）

---

## ✅ 完成标准

### 编译成功
```bash
dotnet build UABEAvalonia.sln -c Release
# 无错误
```

### 命令行测试
```cmd
UABEAvalonia.exe
# 输出包含：UABEAvalonia modifymanifest <input_bundle> <json_file> <output_bundle>

UABEAvalonia.exe modifymanifest input.bundle test.json output.bundle
# 输出：
# [1/5] 加载bundle...
# ...
# ✅ 完成！
```

### 功能验证
```
输出的bundle可以在Unity中加载：
AssetBundle.LoadFromFile("output.bundle")
→ manifest.GetAllAssetBundles() 
→ 返回JSON中定义的bundle列表
```

---

## 📞 完成后

通知Unity端进行集成测试：
```
Unity菜单 → AssetBundles → UABEA → 修改Bundle（使用UABEA）
```

预期：自动调用UABEA.exe完成修改，无需手动操作。