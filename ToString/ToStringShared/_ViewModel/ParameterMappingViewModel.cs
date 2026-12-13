using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PaksPlugin
{
    public class ParameterMappingViewModel : ViewModel
    {
        private string _selectedSourceParameter;
        public string SelectedSourceParameter
        {
            get => _selectedSourceParameter;
            set
            {
                if (SetProperty(ref _selectedSourceParameter, value))
                    OnPropertyChanged(nameof(IsFullySelected));
            }
        }

        private string _selectedTargetParameter;
        public string SelectedTargetParameter
        {
            get => _selectedTargetParameter;
            set
            {
                if (SetProperty(ref _selectedTargetParameter, value))
                    OnPropertyChanged(nameof(IsFullySelected));
            }
        }

        public bool IsFullySelected => !string.IsNullOrEmpty(SelectedSourceParameter) && !string.IsNullOrEmpty(SelectedTargetParameter);
    }
}
