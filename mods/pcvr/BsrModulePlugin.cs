using IPA;

namespace RiftPulse.Pcvr
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class BsrModulePlugin
    {
        private BsrModuleAdapter? _module;
        [Init] public void Initialize() { }

        [OnEnable]
        public void OnEnable()
        {
            if (_module != null) return;
            _module = new BsrModuleAdapter();
            RiftPulseModuleRegistry.Register(_module);
        }

        [OnDisable]
        public void OnDisable()
        {
            var module = _module;
            _module = null;
            if (module != null) RiftPulseModuleRegistry.Unregister("bsr", module);
        }

        [OnExit] public void Shutdown() => OnDisable();
    }

    internal sealed class BsrModuleAdapter : IRiftPulseBsrModule
    {
        public string Id => "bsr";
        public string Title => "SONG REQUESTS";
        public string Description => "Commands, song requests, and queue.";
        public int SortOrder => 20;
        public bool EditingGameplayProfile => RiftPulseSongRequestPanel.EditingGameplayProfile;
        public float PanelWidth { get => RiftPulseSongRequestPanel.PanelWidth; set => RiftPulseSongRequestPanel.PanelWidth = value; }
        public float PanelHeight { get => RiftPulseSongRequestPanel.PanelHeight; set => RiftPulseSongRequestPanel.PanelHeight = value; }

        public void Initialize() => RiftPulseSongRequestPanel.Initialize();
        public void Shutdown() => RiftPulseSongRequestPanel.Shutdown();
        public void OpenSettings() => RiftPulseFlowCoordinator.ShowBsrSettings();
        public void OpenPanel()
        {
            RiftPulseSongRequestPanel.Initialize();
            RiftPulseSongRequestPanel.Show();
        }
        public void Recenter() => RiftPulseSongRequestPanel.Recenter();
        public void SetModuleEnabled(bool enabled) => RiftPulseSongRequestPanel.SetModuleEnabled(enabled);
        public void BeginPlacementProfileEdit() => RiftPulseSongRequestPanel.BeginPlacementProfileEdit();
        public void EndPlacementProfileEdit() => RiftPulseSongRequestPanel.EndPlacementProfileEdit();
        public void SelectPlacementProfile(bool gameplay) => RiftPulseSongRequestPanel.SelectPlacementProfile(gameplay);
    }
}
