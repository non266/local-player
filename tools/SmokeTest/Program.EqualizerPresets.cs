using System.Text.Json;
using System.Text.Json.Nodes;
using 播放器.Core;
using 播放器.Ui;

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckEqualizerPresetStore()
        {
            var root = Path.Combine(AppContext.BaseDirectory, "eq-presets-test");
            TryDeleteDirectory(root);
            Directory.CreateDirectory(root);

            try
            {
                var file = Path.Combine(root, "equalizer-presets.json");
                var store = new EqualizerPresetStore(file);
                var curve = new[] { 3f, 2f, 1f, 0f, -1f, -2f, -3f, 0f, 2f, 4f };

                if (store.IsReadOnly || store.Presets.Count != 0)
                {
                    Log(10, "均衡器预置库：新文件应当可写且为空");
                    return false;
                }

                if (!store.Save("通勤耳机", -2f, curve, out var headset, out var error) || headset == null ||
                    headset.Id.Length != 32 || headset.StateName != EqualizerPresetStore.CustomPrefix + headset.Id)
                {
                    Log(10, "均衡器预置库：保存当前曲线失败：" + error);
                    return false;
                }

                if (!File.Exists(file) || new EqualizerPresetStore(file).Presets.Count != 1)
                {
                    Log(10, "均衡器预置库：保存后重载丢了一套");
                    return false;
                }

                var loaded = new EqualizerPresetStore(file).Presets[0];
                if (loaded.Name != "通勤耳机" || Math.Abs(loaded.Preamp + 2f) > 0.001f ||
                    loaded.Amps.Length != EqualizerCatalog.BandCount ||
                    Math.Abs(loaded.Amps[9] - 4f) > 0.001f)
                {
                    Log(10, "均衡器预置库：重载后名称或曲线分量不对");
                    return false;
                }

                if (store.Save("通勤耳机", 0f, curve, out _, out _))
                {
                    Log(10, "均衡器预置库：允许了重名保存");
                    return false;
                }

                if (store.Save("Rock", 0f, curve, out _, out _))
                {
                    Log(10, "均衡器预置库：允许了与 VLC 自带预置重名");
                    return false;
                }

                if (!store.Save("第二套", 1f, new[] { -1f, -1f, -1f, -1f, -1f, -1f, -1f, -1f, -1f, -1f },
                        out var second, out error) || second == null)
                {
                    Log(10, "均衡器预置库：保存第二套失败：" + error);
                    return false;
                }

                if (!store.Rename(headset.Id, "客厅音箱", out error))
                {
                    Log(10, "均衡器预置库：改名失败：" + error);
                    return false;
                }

                if (!store.Rename(second.Id, "客厅音箱", out _))
                {
                    // 预期失败，下面单独报错
                }
                else
                {
                    Log(10, "均衡器预置库：改名允许了重名");
                    return false;
                }

                var renamed = new EqualizerPresetStore(file).FindById(headset.Id);
                if (renamed == null || renamed.Name != "客厅音箱" || Math.Abs(renamed.Preamp + 2f) > 0.001f ||
                    Math.Abs(renamed.Amps[0] - 3f) > 0.001f)
                {
                    Log(10, "均衡器预置库：改名后名称 / ID / 曲线没有完整保留");
                    return false;
                }

                var exportFile = Path.Combine(root, "exported.json");
                if (!store.ExportTo(exportFile, out error) || !File.Exists(exportFile))
                {
                    Log(10, "均衡器预置库：导出失败：" + error);
                    return false;
                }

                if (store.ExportTo(store.FilePath, out error))
                {
                    Log(10, "均衡器预置库：允许导出到正在使用的 equalizer-presets.json");
                    return false;
                }

                if (!store.ImportJson(File.ReadAllText(exportFile), out var added, out var skipped, out error) ||
                    added != 0 || skipped != 2)
                {
                    Log(10, $"均衡器预置库：同一份文件再导入不幂等（新增 {added}，跳过 {skipped}）：{error}");
                    return false;
                }

                var other = new EqualizerPresetStore(Path.Combine(root, "other.json"));
                if (!other.ImportJson(File.ReadAllText(exportFile), out added, out skipped, out error) ||
                    added != 2 || skipped != 0 || other.Presets.Count != 2)
                {
                    Log(10, "均衡器预置库：导入空库失败：" + error);
                    return false;
                }

                // 同名不同曲线：导入后自动补 (2)，并且与现有 ID 冲突时重新发 ID。
                var conflictDoc = JsonNode.Parse(File.ReadAllText(exportFile))!.AsObject();
                var conflictPresets = conflictDoc["presets"]!.AsArray();
                var incoming = conflictPresets[0]!.AsObject();
                incoming["id"] = headset.Id;
                incoming["name"] = "客厅音箱";
                incoming["preamp"] = 9f;
                var conflictJson = conflictDoc.ToJsonString();

                var beforeConflict = store.Presets.Count;
                if (!store.ImportJson(conflictJson, out added, out skipped, out error) || added != 1 ||
                    skipped != 1 || store.Presets.Count != beforeConflict + 1)
                {
                    Log(10, $"均衡器预置库：同名不同曲线的导入合并结果不对（新增 {added}，跳过 {skipped}）：{error}");
                    return false;
                }

                var imported = store.Presets.Last();
                if (imported.Name != "客厅音箱 (2)" ||
                    string.Equals(imported.Id, headset.Id, StringComparison.OrdinalIgnoreCase))
                {
                    Log(10, $"均衡器预置库：同名冲突补名或撞 ID 重发不对（{imported.Name} / {imported.Id}）");
                    return false;
                }

                if (!store.Delete(second.Id, out error) ||
                    new EqualizerPresetStore(file).FindById(second.Id) != null)
                {
                    Log(10, "均衡器预置库：删除没有从文件里消失");
                    return false;
                }

                var tooMany = new
                {
                    v = 1,
                    presets = Enumerable.Range(0, 50).Select(i => new
                    {
                        id = Guid.NewGuid().ToString("N"),
                        name = "批量预置 " + i,
                        preamp = 0f,
                        amps = Enumerable.Repeat(0f, EqualizerCatalog.BandCount).ToArray(),
                        updatedUtc = DateTime.UtcNow
                    }).ToArray()
                };
                var beforeLimit = store.Presets.Count;
                if (store.ImportJson(JsonSerializer.Serialize(tooMany), out _, out _, out error) ||
                    store.Presets.Count != beforeLimit)
                {
                    Log(10, "均衡器预置库：会超过 50 套的导入没有整批拒绝 / 写了部分");
                    return false;
                }

                // 写失败：临时文件 / 改名失败时内存不能先加一套。
                var blocked = Path.Combine(root, "directory-as-file");
                Directory.CreateDirectory(blocked);
                var failing = new EqualizerPresetStore(blocked);
                if (failing.Save("写不进去", 0f, curve, out _, out _) || failing.Presets.Count != 0 ||
                    Directory.GetFileSystemEntries(blocked).Length != 0)
                {
                    Log(10, "均衡器预置库：写失败时仍然改了内存或留下了半截文件");
                    return false;
                }

                var badFile = Path.Combine(root, "bad.json");
                File.WriteAllText(badFile, "{ this is not json");
                var badText = File.ReadAllText(badFile);
                var badStore = new EqualizerPresetStore(badFile);
                if (!badStore.IsReadOnly ||
                    badStore.Save("只读", 0f, curve, out _, out _) ||
                    File.ReadAllText(badFile) != badText)
                {
                    Log(10, "均衡器预置库：损坏文件不是只读，或被覆盖了");
                    return false;
                }

                var state = new EqualizerState();
                state.CopyFrom(renamed!.ToCatalogPreset());
                if (state.PresetName != renamed.StateName || state.Amps.Length != EqualizerCatalog.BandCount)
                {
                    Log(10, "均衡器预置库：自定义令牌没有进入现有 EqualizerState.PresetName");
                    return false;
                }

                Log(10, "均衡器预置库正常：保存 / 重载 / 改名 / 删除、重名与上限整批拒绝、导出拒绝活文件、"
                        + "导入幂等与同名补名、写失败和损坏只读都正确");
                return true;
            }
            catch (Exception ex)
            {
                Log(10, "均衡器预置库检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }

        private static bool CheckEqualizerPresetUi()
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "eq-presets-ui");
            TryDeleteDirectory(folder);
            Directory.CreateDirectory(folder);

            try
            {
                var store = new EqualizerPresetStore(Path.Combine(folder, "presets.json"));
                var curve = new[] { 2f, 2f, 2f, 1f, 0f, 0f, -1f, -2f, -2f, -2f };
                if (!store.Save("界面测试", -1f, curve, out var preset, out var error) || preset == null)
                {
                    Log(10, "均衡器预置界面：准备预置失败：" + error);
                    return false;
                }

                var state = new EqualizerState { Enabled = true };
                using (var dialog = new EqualizerDialog(state, Themes.Light, store))
                {
                    dialog.RebuildPresetMenuForTest();
                    var item = dialog.PresetMenuForTest.Items
                        .OfType<ToolStripMenuItem>()
                        .FirstOrDefault(i => i.Text != null && i.Text.StartsWith("界面测试", StringComparison.Ordinal));
                    if (item == null)
                    {
                        Log(10, "均衡器预置界面：自定义预置没有出现在窗口的预置菜单里");
                        return false;
                    }

                    item.PerformClick();
                    if (dialog.CurrentStateForTest.PresetName != preset.StateName ||
                        Math.Abs(dialog.CurrentStateForTest.Amps[0] - 2f) > 0.001f ||
                        !dialog.CurrentStateForTest.Enabled)
                    {
                        Log(10, "均衡器预置界面：点选自定义预置没有复制曲线 / 启用 / 记下名称");
                        return false;
                    }

                    if (!dialog.PresetButtonForTest.Text.Contains("界面测试", StringComparison.Ordinal))
                    {
                        Log(10, "均衡器预置界面：选中后按钮没有显示自定义名称");
                        return false;
                    }
                }

                using (var manager = new EqualizerPresetManagerDialog(store, Themes.Light))
                {
                    if (manager.PresetsForTest.Count != 1 || manager.PresetsForTest[0].Name != "界面测试")
                    {
                        Log(10, "均衡器预置界面：管理窗口没有列出已保存的预置");
                        return false;
                    }
                }

                using (var nameDialog = new EqualizerPresetNameDialog(
                           "保存均衡器为预设", "名称：", "   ", Themes.Light))
                {
                    nameDialog.ConfirmForTest();
                    if (nameDialog.ErrorForTest.Text.Length == 0 || nameDialog.DialogResult == DialogResult.OK)
                    {
                        Log(10, "均衡器预置界面：名称输入窗口接受了全空白名称");
                        return false;
                    }

                    nameDialog.NameBoxForTest.Text = "新的名字";
                    nameDialog.ConfirmForTest();
                    if (nameDialog.DialogResult != DialogResult.OK)
                    {
                        Log(10, "均衡器预置界面：名称输入窗口没有接受合法名称");
                        return false;
                    }
                }

                // 主菜单：自定义子菜单能看到；删除正在用的预置只清名称、不改声音曲线。
                var defaultFile = Path.Combine(AppSettings.SettingsDirectory, EqualizerPresetStore.FileName);
                TryDelete(defaultFile);
                using (var form = new 播放器.MainForm(Array.Empty<string>()))
                {
                    form.Show();
                    PumpMessages(200);

                    var mainStore = form.EqualizerPresets;
                    if (!mainStore.Save("主菜单预置", 3f, curve, out var menuPreset, out error) || menuPreset == null)
                    {
                        Log(10, "均衡器预置主菜单：保存失败：" + error);
                        return false;
                    }

                    form.RefreshEqualizerPresetMenusForTest();
                    var submenu = form.MenuEqualizerCustomPresetsForTest;
                    var menuItem = submenu?.DropDownItems
                        .OfType<ToolStripMenuItem>()
                        .FirstOrDefault(i => i.Text == "主菜单预置");
                    if (menuItem == null)
                    {
                        Log(10, "均衡器预置主菜单：自定义预置没有出现在「播放 → 均衡器」里");
                        return false;
                    }

                    menuItem.PerformClick();
                    if (form.Settings.Equalizer.PresetName != menuPreset.StateName ||
                        Math.Abs(form.Settings.Equalizer.Amps[0] - 2f) > 0.001f)
                    {
                        Log(10, "均衡器预置主菜单：点选没有应用自定义曲线");
                        return false;
                    }

                    var curveBefore = (float[])form.Settings.Equalizer.Amps.Clone();
                    if (!mainStore.Delete(menuPreset.Id, out error))
                    {
                        Log(10, "均衡器预置主菜单：删除失败：" + error);
                        return false;
                    }

                    form.RefreshEqualizerPresetMenusForTest();
                    if (form.Settings.Equalizer.PresetName.Length != 0 ||
                        !curveBefore.SequenceEqual(form.Settings.Equalizer.Amps))
                    {
                        Log(10, "均衡器预置主菜单：删掉正在用的预置后名称没清或声音曲线被改了");
                        return false;
                    }

                    form.Close();
                    PumpMessages(200);
                }

                Log(10, "均衡器预置界面正常：窗口与主菜单都能看到 / 选中自定义预置，名称输入挡住空名，"
                        + "删除正在使用的预置保留曲线");
                return true;
            }
            catch (Exception ex)
            {
                Log(10, "均衡器预置界面检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                TryDeleteDirectory(folder);
                TryDelete(Path.Combine(AppSettings.SettingsDirectory, EqualizerPresetStore.FileName));
            }
        }
    }
}
