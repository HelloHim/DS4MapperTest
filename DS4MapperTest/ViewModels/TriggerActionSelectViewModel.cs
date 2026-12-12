using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DS4MapperTest.TriggerActions;

namespace DS4MapperTest.ViewModels
{
    public class TriggerActionSelectViewModel
    {
        private Mapper mapper;
        private TriggerMapAction action;

        public IReadOnlyList<TriggerModeChoice> ModeItems => TriggerModeOptions.All;
        public string ModeDescription => selectedIndex < 0 ? string.Empty : ModeItems[selectedIndex].Description;
        private int selectedIndex = -1;
        public int SelectedIndex
        {
            get => selectedIndex;
            set
            {
                if (selectedIndex == value || value < 0 || value >= ModeItems.Count) return;
                selectedIndex = value;
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public event EventHandler SelectedIndexChanged;

        public TriggerActionSelectViewModel(Mapper mapper, TriggerMapAction action)
        {
            this.mapper = mapper;
            this.action = action;
        }

        public void PrepareView()
        {
            selectedIndex = (int)TriggerModeOptions.Read(action);
        }
    }
}
