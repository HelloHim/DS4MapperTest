using System;
using System.ComponentModel;
using DS4MapperTest.StickActions;

namespace DS4MapperTest.ViewModels.StickActionPropViewModels
{
    public class StickMouseAreaPropViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        private Mapper mapper;
        public Mapper Mapper
        {
            get => mapper;
        }

        private StickMouseArea action;
        public StickMouseArea Action
        {
            get => action;
        }

        public string Name
        {
            get => action.Name;
            set
            {
                if (action.Name == value) return;
                action.Name = value;
                Changed(StickMouseArea.PropertyKeyStrings.NAME, nameof(Name));
            }
        }

        // MOUSE_RING_RADIUS: the pixels the cursor moves for a stick travel from the centre to the edge.
        public double RadiusPixels
        {
            get => action.RadiusPixels;
            set
            {
                if (action.RadiusPixels == value) return;
                action.RadiusPixels = value;
                Changed(StickMouseArea.PropertyKeyStrings.RADIUS_PIXELS, nameof(RadiusPixels));
            }
        }

        public event EventHandler ActionPropertyChanged;
        public event EventHandler<StickMapAction> ActionChanged;

        private bool usingRealAction = false;

        public StickMouseAreaPropViewModel(Mapper mapper, StickMapAction action)
        {
            this.mapper = mapper;
            this.action = action as StickMouseArea;

            // Check if base ActionLayer action from composite layer
            if (action.ParentAction == null &&
                mapper.EditActionSet.UsingCompositeLayer &&
                !mapper.EditLayer.LayerActions.Contains(action) &&
                MapAction.IsSameType(mapper.EditActionSet.DefaultActionLayer.normalActionDict[action.MappingId], action))
            {
                StickMouseArea baseLayerAction = mapper.EditActionSet.DefaultActionLayer.normalActionDict[action.MappingId] as StickMouseArea;
                StickMouseArea tempAction = new StickMouseArea();
                tempAction.SoftCopyFromParent(baseLayerAction);
                tempAction.Id = mapper.EditLayer.FindNextAvailableId();
                this.action = tempAction;

                ActionPropertyChanged += ReplaceExistingLayerAction;
            }
        }

        private void Changed(string key, string propertyName)
        {
            action.ChangedProperties.Add(key);
            action.RaiseNotifyPropertyChange(mapper, key);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            ActionPropertyChanged?.Invoke(this, EventArgs.Empty);
        }

        private void ReplaceExistingLayerAction(object sender, EventArgs e)
        {
            if (!usingRealAction)
            {
                mapper.ProcessMappingChangeAction(() =>
                {
                    this.action.ParentAction.Release(mapper, ignoreReleaseActions: true);

                    mapper.EditLayer.AddStickAction(this.action);
                    if (mapper.EditActionSet.UsingCompositeLayer)
                    {
                        mapper.EditActionSet.RecompileCompositeLayer(mapper);
                    }
                    else
                    {
                        mapper.EditLayer.SyncActions();
                        mapper.EditActionSet.ClearCompositeLayerActions();
                        mapper.EditActionSet.PrepareCompositeLayer();
                    }
                });

                usingRealAction = true;

                ActionChanged?.Invoke(this, action);
            }
        }
    }
}
