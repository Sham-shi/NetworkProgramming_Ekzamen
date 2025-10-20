namespace Shared;

public class OrderDto
{
    public string ClientFullName { get; set; } = string.Empty;
    public string ClientPhone { get; set; } = string.Empty;
    public string TrainerFullName { get; set; } = string.Empty;
    public string WorkoutTypeName { get; set; } = string.Empty;
    public int WorkoutCount { get; set; }
    public DateTime OrderDateTime { get; set; }
}
