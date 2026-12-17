namespace Application.Models
{
    public class CreateLiveStreamResult
    {
        public string Id { get; set; } = null!;
        public string Title { get; set; } = null!;
        public string PushUrl { get; set; } = null!;
        public string StreamKey { get; set; } = null!;
        public string PlayUrl { get; set; } = null!;
        public string Status { get; set; } = null!;
        public string[] GuideLines { get; set; } = null!;
    }
}
