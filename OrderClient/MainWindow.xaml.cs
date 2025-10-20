using Bogus;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using RabbitMQ.Client;
using Serilog;
using Shared;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OrderClient
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private List<Trainer> _trainers = new();
        private List<WorkoutType> _workouts = new();
        private bool _isDataLoaded = false;

        public MainWindow()
        {
            InitializeComponent();

            Loaded += OnWindowLoaded;
        }

        private async void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (!_isDataLoaded)
            {
                _isDataLoaded = true;
                await LoadDataAsync();
            }
        }

        private async Task LoadDataAsync()
        {
            try
            {
                using var context = new FitnessContext();
                await context.Database.EnsureCreatedAsync();

                // Проверяем, есть ли уже данные (достаточно проверить одну таблицу)
                var hasWorkouts = await context.WorkoutTypes.AnyAsync(w => w.Name == "Силовая");

                if (!hasWorkouts)
                {
                    await SeedInitialDataAsync(context);
                }

                _trainers = await context.Trainers.ToListAsync();
                _workouts = await context.WorkoutTypes.ToListAsync();

                // Обновляем UI в основном потоке
                await Dispatcher.InvokeAsync(() =>
                {
                    TrainerComboBox.ItemsSource = _trainers;
                    WorkoutComboBox.ItemsSource = _workouts;
                });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Ошибка загрузки данных");
                await Dispatcher.InvokeAsync(() =>
                {
                    StatusText.Text = "Ошибка загрузки данных.";
                    StatusText.Foreground = new SolidColorBrush(Colors.Red);
                });
            }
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
                // Сохраняем всё за один раз
                await context.SaveChangesAsync();
                Log.Information("Seed-данные успешно загружены в БД");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Ошибка при загрузке seed-данных");
                throw; // чтобы поймалось в LoadDataAsync
            }
        }

        private void OnTrainerSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            var trainer = TrainerComboBox.SelectedItem as Trainer;
            TrainerPhoto.Source = trainer != null && File.Exists(trainer.PhotoPath)
                ? new BitmapImage(new Uri(trainer.PhotoPath, UriKind.RelativeOrAbsolute))
                : null;
        }

        private void OnWorkoutSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            var workout = WorkoutComboBox.SelectedItem as WorkoutType;
            if (workout != null)
            {
                WorkoutDescriptionText.Text = workout?.Description ?? "";

                // Обновляем цену с учётом текущего количества
                UpdatePriceDisplay();
            }
            else
            {
                PriceText.Text = "";
                WorkoutDescriptionText.Text = "";
            }
        }

        private async void OnOrderClick(object sender, RoutedEventArgs e)
        {
            var clientName = ClientNameBox.Text.Trim();
            var phone = ClientPhoneBox.Text.Trim();
            var trainer = TrainerComboBox.SelectedItem as Trainer;
            var workout = WorkoutComboBox.SelectedItem as WorkoutType;
            int count = WorkoutCountBox.Value ?? 1;

            if (string.IsNullOrWhiteSpace(clientName) || string.IsNullOrWhiteSpace(phone) || trainer == null || workout == null)
            {
                StatusText.Text = "Заполните все поля!";
                StatusText.Foreground = new SolidColorBrush(Colors.Red);
                return;
            }

            var dto = new OrderDto
            {
                ClientFullName = clientName,
                ClientPhone = phone,
                TrainerFullName = trainer.FullName,
                WorkoutTypeName = workout.Name,
                WorkoutCount = count,
                OrderDateTime = DateTime.Now
            };

            try
            {
                await SendToRabbitMQAsync(dto);
                StatusText.Text = "Заказ отправлен!";
                StatusText.Foreground = new SolidColorBrush(Colors.Green);
                Log.Information("Заказ отправлен: {@Order}", dto);
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Ошибка: {ex.Message}";
                StatusText.Foreground = new SolidColorBrush(Colors.Red);
                Log.Error(ex, "Ошибка отправки заказа");
            }
        }

        private async Task SendToRabbitMQAsync(OrderDto dto)
        {
            var factory = new ConnectionFactory { HostName = "localhost" };
            using var connection = await factory.CreateConnectionAsync();
            using var channel = await connection.CreateChannelAsync();

            await channel.QueueDeclareAsync("fitness_orders", false, false, false, null);
            Log.Information("Канал создан");

            var json = JsonConvert.SerializeObject(dto);
            var body = Encoding.UTF8.GetBytes(json);
            await channel.BasicPublishAsync("", "fitness_orders", body);
            Log.Information($"Заказ {json} отправлен");
        }

        private void Random_Click(object sender, RoutedEventArgs e)
        {
            var faker = new Faker("ru");
            var clientName = faker.Person.FullName;
            var phone = faker.Phone.PhoneNumber("+7 (###) ###-##-##");

            ClientNameBox.Text = clientName;
            ClientPhoneBox.Text = phone;
        }

        private void WorkoutCountBox_ValueChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            UpdatePriceDisplay();
        }

        private void UpdatePriceDisplay()
        {
            var workout = WorkoutComboBox.SelectedItem as WorkoutType;
            if (workout == null)
            {
                //PriceText.Text = "";
                return;
            }

            // Получаем текущее значение из IntegerUpDown
            int count = WorkoutCountBox.Value ?? 1;

            var total = workout.Price * count;
            PriceText.Text = $"Стоимость: {total:C} ({workout.Price:C} × {count})";
            PriceText.Foreground = new SolidColorBrush(Colors.Green);
        }
    }
}