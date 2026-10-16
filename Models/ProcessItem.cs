namespace HTTPRequestIT.Models
{
    public class ProcessItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Title { get; set; } = "";
        public string ExePath { get; set; } = "";
        public bool Is64Bit { get; set; } = true;
        public string DisplayText => string.IsNullOrWhiteSpace(Title) ? $"{Name} (PID: {Id})" : $"{Name} - \"{Title}\" (PID: {Id})";
    }
}
