namespace Shared;

public class Order
{
    public int Id { get; set; }
    public int ClientId { get; set; }
    public int TrainerId { get; set; }
    public int WorkoutTypeId { get; set; }
    public int WorkoutCount { get; set; } = 1;
    public DateTime OrderDateTime { get; set; }
}
