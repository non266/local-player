using System.Linq;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

// 「播放」菜单下的均衡器：预置、自定义、启用开关。

namespace 播放器
{
    /// <summary>「播放 → 均衡器」：预置曲线、自定义对话框、启用开关。</summary>
    public partial class MainForm
    {
        private ToolStripMenuItem? _menuEqualizer;

        private ToolStripMenuItem? _menuEqEnabled;

        private ToolStripMenuItem? _menuEqCustomPresets;

        private ToolStripMenuItem? _menuEqSavePreset;

        private ToolStripMenuItem? _menuEqManagePresets;

        private EqualizerPresetStore? _equalizerPresetStore;

        internal EqualizerPresetStore EqualizerPresets =>
            _equalizerPresetStore ??= new EqualizerPresetStore();

        // =====================================================================
        // 均衡器
        // =====================================================================
        private void ConfigureEqualizerMenu()
        {
            _menuEqualizer = new ToolStripMenuItem("均衡器");

            _menuEqEnabled = new ToolStripMenuItem("启用均衡器") { CheckOnClick = true };
            _menuEqEnabled.Click += (s, e) =>
            {
                _settings.Equalizer.Enabled = _menuEqEnabled.Checked;
                ApplyEqualizer();
                SetStatus(_menuEqEnabled.Checked ? "均衡器已启用" : "均衡器已关闭");
            };

            _menuEqualizer.DropDownItems.Add(_menuEqEnabled);
            _menuEqualizer.DropDownItems.Add(new ToolStripSeparator());

            foreach (var preset in EqualizerCatalog.Presets)
            {
                var item = new ToolStripMenuItem($"{preset.DisplayName}（{preset.Name}）") { Tag = preset };
                item.Click += (s, e) => SelectEqualizerPreset((EqualizerPreset)item.Tag!);
                _menuEqualizer.DropDownItems.Add(item);
            }

            _menuEqualizer.DropDownItems.Add(new ToolStripSeparator());

            _menuEqCustomPresets = new ToolStripMenuItem("自定义预置");
            _menuEqualizer.DropDownItems.Add(_menuEqCustomPresets);

            _menuEqSavePreset = new ToolStripMenuItem("保存当前为预设…");
            _menuEqSavePreset.Click += (s, e) => SaveCurrentEqualizerPreset();
            _menuEqualizer.DropDownItems.Add(_menuEqSavePreset);

            _menuEqManagePresets = new ToolStripMenuItem("管理自定义预置…");
            _menuEqManagePresets.Click += (s, e) => ManageEqualizerPresets();
            _menuEqualizer.DropDownItems.Add(_menuEqManagePresets);

            _menuEqualizer.DropDownItems.Add(new ToolStripSeparator());

            var customize = new ToolStripMenuItem("自定义…");
            customize.Click += (s, e) => CustomizeEqualizer();
            _menuEqualizer.DropDownItems.Add(customize);

            var reset = new ToolStripMenuItem("恢复平坦");
            reset.Click += (s, e) =>
            {
                _settings.Equalizer.Reset();
                _settings.Equalizer.Enabled = true;
                ApplyEqualizer();
                SetStatus("均衡器已恢复平坦");
            };
            _menuEqualizer.DropDownItems.Add(reset);

            _menuEqualizer.DropDownOpening += (s, e) =>
            {
                RebuildCustomEqualizerPresetMenu();
                UpdateEqualizerMenuChecks();
            };

            menuPlayback.DropDownItems.Add(new ToolStripSeparator());
            menuPlayback.DropDownItems.Add(_menuEqualizer);
            RebuildCustomEqualizerPresetMenu();
            SyncEqualizerPresetReference();
        }

        private void SelectEqualizerPreset(EqualizerPreset preset)
        {
            _settings.Equalizer.CopyFrom(preset);
            ApplyEqualizer();
            SetStatus("均衡器：" + preset.DisplayName);
        }

        private void CustomizeEqualizer()
        {
            var updated = EqualizerDialog.Show(this, _settings.Equalizer, _palette, EqualizerPresets);

            // 在均衡器窗口里管理过预设后，即使取消窗口，预设库的改动也已经在磁盘上；
            // 这里要把主设置里指向已删除预置的名字清掉，但保持当前声音曲线不变。
            SyncEqualizerPresetReference();

            if (updated == null) return;

            _settings.Equalizer = updated;
            ApplyEqualizer();
            SetStatus(updated.Enabled ? "均衡器设置已应用" : "均衡器已关闭");
        }

        private void ApplyEqualizer()
        {
            _engine.ApplyEqualizer(_settings.Equalizer);
            UpdateEqualizerMenuChecks();
        }

        private void RebuildCustomEqualizerPresetMenu()
        {
            var menu = _menuEqCustomPresets;
            if (menu == null) return;

            menu.DropDownItems.Clear();
            var store = EqualizerPresets;

            foreach (var preset in store.Presets
                         .OrderBy(p => p.Name, System.StringComparer.CurrentCultureIgnoreCase))
            {
                var item = new ToolStripMenuItem(preset.Name)
                {
                    Tag = preset.ToCatalogPreset()
                };
                item.Click += (s, e) => SelectEqualizerPreset((EqualizerPreset)item.Tag!);
                menu.DropDownItems.Add(item);
            }

            if (menu.DropDownItems.Count == 0)
            {
                menu.DropDownItems.Add(new ToolStripMenuItem(store.IsReadOnly
                    ? "（预置库只读）"
                    : "（还没有自定义预置）") { Enabled = false });
            }

            if (_menuEqSavePreset != null)
                _menuEqSavePreset.Enabled = !store.IsReadOnly &&
                                             store.Presets.Count < EqualizerPresetStore.MaximumPresets;
        }

        private void SaveCurrentEqualizerPreset()
        {
            var store = EqualizerPresets;

            if (store.IsReadOnly || store.Presets.Count >= EqualizerPresetStore.MaximumPresets) return;

            while (true)
            {
                var name = EqualizerPresetNameDialog.Ask(
                    this,
                    "保存均衡器为预设",
                    "给当前曲线起个名字（只保存曲线，不改是否启用）：",
                    string.Empty,
                    _palette);

                if (name == null) return;

                if (store.Save(name, _settings.Equalizer.Preamp, _settings.Equalizer.NormalizedAmps(),
                        out var preset, out var error))
                {
                    _settings.Equalizer.PresetName = preset!.StateName;
                    RebuildCustomEqualizerPresetMenu();
                    UpdateEqualizerMenuChecks();
                    SetStatus("已保存均衡器预置：" + preset.Name);
                    return;
                }

                MessageBox.Show(this, error, "保存失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ManageEqualizerPresets()
        {
            using var dialog = new EqualizerPresetManagerDialog(EqualizerPresets, _palette);
            dialog.ShowDialog(this);
            SyncEqualizerPresetReference();
            RebuildCustomEqualizerPresetMenu();
            UpdateEqualizerMenuChecks();
        }

        private void SyncEqualizerPresetReference()
        {
            var state = _settings.Equalizer;

            if (!string.IsNullOrEmpty(state.PresetName) &&
                state.PresetName.StartsWith(EqualizerPresetStore.CustomPrefix, System.StringComparison.OrdinalIgnoreCase) &&
                EqualizerPresets.Find(state.PresetName) == null)
                state.PresetName = string.Empty;
        }

        internal ToolStripMenuItem? MenuEqualizerForTest => _menuEqualizer;

        internal ToolStripMenuItem? MenuEqualizerCustomPresetsForTest => _menuEqCustomPresets;

        internal void RefreshEqualizerPresetMenusForTest()
        {
            SyncEqualizerPresetReference();
            RebuildCustomEqualizerPresetMenu();
            UpdateEqualizerMenuChecks();
        }

        private void UpdateEqualizerMenuChecks()
        {
            if (_menuEqualizer == null) return;

            var state = _settings.Equalizer;

            if (_menuEqEnabled != null) _menuEqEnabled.Checked = state.Enabled;

            foreach (ToolStripItem item in _menuEqualizer.DropDownItems)
            {
                if (item is ToolStripMenuItem { Tag: EqualizerPreset preset } menuItem)
                    menuItem.Checked = state.Enabled && state.Matches(preset);
            }

            if (_menuEqCustomPresets != null)
            {
                foreach (ToolStripItem item in _menuEqCustomPresets.DropDownItems)
                {
                    if (item is ToolStripMenuItem { Tag: EqualizerPreset preset } menuItem)
                        menuItem.Checked = state.Enabled && state.Matches(preset);
                }
            }
        }
    }
}
