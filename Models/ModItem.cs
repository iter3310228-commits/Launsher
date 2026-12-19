using System.Windows;

namespace MyMcLauncher.Models
{
    public class ModItem
    {
        public string ProjectId { get; set; } = "";
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public string IconUrl { get; set; } = "";
        public Visibility AddBtnVisibility { get; set; } = Visibility.Visible;
        public Visibility InstalledVisibility { get; set; } = Visibility.Collapsed;
    }
}
