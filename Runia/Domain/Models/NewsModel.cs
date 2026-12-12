using CommunityToolkit.Mvvm.ComponentModel;
using System.Text.Json.Serialization;
using System;

namespace Runia.Domain.Models
{
    public partial class NewsItem : ObservableObject
    {
        [JsonPropertyName("title")] public string Title { get; set; } = string.Empty;
        [JsonPropertyName("shortDesc")] public string Description { get; set; } = string.Empty;
        [JsonPropertyName("date")] public DateTimeOffset Date { get; set; }
        [JsonIgnore] public string ShortDate => Date.ToLocalTime().ToString("d MMMM", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
        private string _imageUrl = string.Empty;
        [JsonPropertyName("imageUrl")]
        public string ImageUrl
        {
            get => _imageUrl;
            set
            {
                if (_imageUrl == value) return;
                _imageUrl = value ?? string.Empty;
                OnPropertyChanged(nameof(ImageUrl));
                OnPropertyChanged(nameof(DisplayImageUrl));
            }
        }
        [JsonPropertyName("fullContent")] public string FullContent { get; set; } = string.Empty;
        [ObservableProperty]
        [JsonIgnore]
        private string? _localImagePath;

        partial void OnLocalImagePathChanged(string? value) => OnPropertyChanged(nameof(DisplayImageUrl));

        [JsonIgnore]
        public string DisplayImageUrl => !string.IsNullOrWhiteSpace(LocalImagePath)
            ? LocalImagePath
            : "avares://Runia/assets/Images/news_default.png";
    }
}
