using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Serilog;
using Shared;
using System.Text;

namespace OrderProcessor;

public class Worker : BackgroundService
{
    //private readonly ILogger<Worker> _logger;
    private IConnection? _connection;
    private IChannel? _channel;

    public Worker()
    {
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        Log.Information("Подключение к RabbitMQ...");
        var factory = new ConnectionFactory { HostName = "localhost" };
        _connection = await factory.CreateConnectionAsync(cancellationToken);
        _channel = await _connection.CreateChannelAsync(options: null, cancellationToken: cancellationToken);

        await _channel.QueueDeclareAsync(
            queue: "fitness_orders",
            durable: false,
            exclusive: false,
            autoDelete: false,
            arguments: null);

        Log.Information("Подключено к очереди 'fitness_orders'");
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_channel == null)
            throw new InvalidOperationException("Канал не открыт");

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += async (model, ea) =>
        {
            try
            {
                var body = ea.Body.ToArray();
                var json = Encoding.UTF8.GetString(body);
                var dto = JsonConvert.DeserializeObject<OrderDto>(json)
                    ?? throw new InvalidOperationException("Сообщение пустое");

                await ProcessOrderAsync(dto);
                await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
                Log.Information("Заказ обработан: {@Order}", dto);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Ошибка обработки заказа");
                await _channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
            }
        };

        await _channel.BasicConsumeAsync(
            queue: "fitness_orders",
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task ProcessOrderAsync(OrderDto dto)
    {
        using var context = new FitnessContext();
        await context.Database.EnsureCreatedAsync();

        // Проверяем, есть ли уже данные (достаточно проверить одну таблицу)
        var hasWorkouts = await context.WorkoutTypes.AnyAsync(w => w.Name == "Силовая");

        if (!hasWorkouts)
        {
            await SeedInitialDataAsync(context);
        }

        var client = await context.Clients
            .FirstOrDefaultAsync(c => c.FullName == dto.ClientFullName && c.Phone == dto.ClientPhone);

        if (client == null)
        {
            client = new Client { FullName = dto.ClientFullName, Phone = dto.ClientPhone };
            context.Clients.Add(client);
            await context.SaveChangesAsync();
        }

        var trainer = await context.Trainers
            .FirstOrDefaultAsync(t => t.FullName == dto.TrainerFullName)
            ?? throw new InvalidOperationException($"Тренер не найден: {dto.TrainerFullName}");

        var workout = await context.WorkoutTypes
            .FirstOrDefaultAsync(w => w.Name == dto.WorkoutTypeName)
            ?? throw new InvalidOperationException($"Тип тренировки не найден: {dto.WorkoutTypeName}");

        var order = new Order
        {
            ClientId = client.Id,
            TrainerId = trainer.Id,
            WorkoutTypeId = workout.Id,
            WorkoutCount = dto.WorkoutCount,
            OrderDateTime = dto.OrderDateTime
        };

        context.Orders.Add(order);
        await context.SaveChangesAsync();
    }

    private async Task SeedInitialDataAsync(FitnessContext context)
    {
        var locations = new List<Location>
        {
            new Location { Id = 1, Address = "ул. Спортивная, 10" },
            new Location { Id = 2, Address = "пр. Здоровья, 25" }
        };

        var workouts = new List<WorkoutType>
        {
            new WorkoutType
            {
                Id = 1,
                Name = "Силовая",
                Price = 1500,
                Description = "Тренировка с отягощениями для развития мышечной массы и силы."
            },
            new WorkoutType
            {
                Id = 2,
                Name = "Кардио",
                Price = 1200,
                Description = "Аэробная нагрузка для укрепления сердечно-сосудистой системы и сжигания жира."
            },
            new WorkoutType
            {
                Id = 3,
                Name = "Йога",
                Price = 1000,
                Description = "Практика растяжки, дыхания и медитации для гибкости и спокойствия."
            },
            new WorkoutType
            {
                Id = 4,
                Name = "Кроссфит",
                Price = 1800,
                Description = "Интенсивные функциональные тренировки на выносливость и общую физическую подготовку."
            }
        };

        var trainers = new List<Trainer>
        {
            new Trainer { FullName = "Иван Петров", LocationId = 1, PhotoPath = "Photos/ivan.jpg" },
            new Trainer { FullName = "Анна Сидорова", LocationId = 1, PhotoPath = "Photos/anna.jpg" },
            new Trainer { FullName = "Максим Козлов", LocationId = 2, PhotoPath = "Photos/max.jpg" },
            new Trainer { FullName = "Вероника Махальская", LocationId = 2, PhotoPath = "Photos/vera.jpg" }
        };

        try
        {
            await context.Locations.AddRangeAsync(locations);
            await context.WorkoutTypes.AddRangeAsync(workouts);
            await context.Trainers.AddRangeAsync(trainers);

            await context.SaveChangesAsync();
            Log.Information("Seed-данные успешно загружены в БД");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Ошибка при загрузке seed-данных");
            throw;
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        Log.Information("Завершение работы...");
        try
        {
            if (_channel != null)
                await _channel.CloseAsync(cancellationToken);
            if (_connection != null)
                await _connection.CloseAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Ошибка при закрытии соединения");
        }
        finally
        {
            Log.Information("Остановка канала и соединения...");
            _channel?.Dispose();
            _connection?.Dispose();
        }
        await base.StopAsync(cancellationToken);
    }
}
