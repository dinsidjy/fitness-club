using System;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace FitnessClub
{
    public partial class MainWindow : Window
    {
        private Captcha _loginCaptcha;
        private Captcha _registrationCaptcha;
        private AppUser _user;
        private DataTable _lastReport;
        private ApiServer _apiServer;
        private readonly string[] _days = { "Понедельник", "Вторник", "Среда", "Четверг", "Пятница", "Суббота", "Воскресенье" };

        public MainWindow()
        {
            InitializeComponent();
            NewLoginCaptcha();
            NewRegistrationCaptcha();
            ClassDayInput.ItemsSource = _days;
            PaymentMethodInput.ItemsSource = new[] { "Карта", "Наличные", "Перевод" };
            PaymentMethodInput.SelectedIndex = 0;
            BookingDateInput.SelectedDate = DateTime.Today;
            MembershipStartInput.SelectedDate = DateTime.Today;
            MembershipEndInput.SelectedDate = DateTime.Today.AddMonths(1);
            ReportStart.SelectedDate = DateTime.Today.AddDays(-30);
            ReportEnd.SelectedDate = DateTime.Today;
            RegBirth.SelectedDate = DateTime.Today.AddYears(-18);
        }

        private void NewLoginCaptcha()
        {
            _loginCaptcha = new Captcha();
            CaptchaQuestion.Text = _loginCaptcha.Question;
            CaptchaAnswer.Clear();
        }

        private void NewRegistrationCaptcha()
        {
            _registrationCaptcha = new Captcha();
            RegCaptchaQuestion.Text = "CAPTCHA: " + _registrationCaptcha.Question;
            RegCaptchaAnswer.Clear();
        }

        private void RefreshCaptcha_Click(object sender, RoutedEventArgs e) => NewLoginCaptcha();

        private void Login_Click(object sender, RoutedEventArgs e)
        {
            if (!_loginCaptcha.Validate(CaptchaAnswer.Text))
            {
                MessageBox.Show("Неверно решена CAPTCHA.", "Проверка", MessageBoxButton.OK, MessageBoxImage.Warning);
                NewLoginCaptcha();
                return;
            }

            try
            {
                Database.EnsureDemoAccounts();
                _user = Database.Authenticate(LoginBox.Text, PasswordBox.Password);
                if (_user == null)
                {
                    MessageBox.Show("Неверный логин или пароль.", "Вход", MessageBoxButton.OK, MessageBoxImage.Warning);
                    NewLoginCaptcha();
                    return;
                }
                LoginPanel.Visibility = Visibility.Collapsed;
                RegistrationPanel.Visibility = Visibility.Collapsed;
                AppPanel.Visibility = Visibility.Visible;
                CurrentUserText.Text = _user.DisplayName + " • " + RoleName(_user.Role);
                ApplyRole();
                LoadAll();
                try
                {
                    _apiServer = new ApiServer();
                    _apiServer.Start();
                }
                catch
                {
                    // API may already be active on this computer; desktop functions remain available.
                }
                ShowView("Home");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось подключиться к базе данных.\n\n" + ex.Message +
                    "\n\nПроверьте, что DatabaseSetup.sql выполнен в базе user48_db.", "Ошибка подключения",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string RoleName(string role)
        {
            switch (role)
            {
                case "Admin": return "Администратор";
                case "Trainer": return "Тренер";
                default: return "Клиент";
            }
        }

        private void ApplyRole()
        {
            bool admin = _user.Role == "Admin";
            bool trainer = _user.Role == "Trainer";
            foreach (Button button in Navigation.Children.OfType<Button>())
            {
                string section = Convert.ToString(button.Tag);
                bool allowed = admin ||
                    (trainer && (section == "Home" || section == "Classes" || section == "Bookings" || section == "Attendance" || section == "Reports")) ||
                    (_user.Role == "Client" && (section == "Home" || section == "Classes" || section == "Bookings" || section == "Memberships"));
                button.Visibility = allowed ? Visibility.Visible : Visibility.Collapsed;
            }
            MembershipEntryPanel.Visibility = admin ? Visibility.Visible : Visibility.Collapsed;
        }

        private void LoadAll()
        {
            LoadClients();
            LoadTrainers();
            LoadClasses();
            LoadBookings();
            LoadAttendance();
            LoadMemberships();
            LoadPayments();
            LoadHome();
        }

        private void LoadHome()
        {
            ClientCount.Text = Convert.ToString(Database.Scalar("SELECT COUNT(*) FROM dbo.[3Clients]"));
            TrainerCount.Text = Convert.ToString(Database.Scalar("SELECT COUNT(*) FROM dbo.[3Trainers]"));
            ClassCount.Text = Convert.ToString(Database.Scalar("SELECT COUNT(*) FROM dbo.[3FitnessClasses]"));
            MembershipCount.Text = Convert.ToString(Database.Scalar("SELECT COUNT(*) FROM dbo.[3ClientMemberships] WHERE Status='Активен' AND GETDATE() BETWEEN StartDate AND EndDate"));
            HomeScheduleGrid.ItemsSource = Database.Query(
                @"SELECT c.ClassName AS Занятие, t.FullName AS Тренер, c.WeekDay AS День, c.StartTime AS Время,
                         c.Capacity AS Мест, (SELECT COUNT(*) FROM dbo.[3Bookings] b WHERE b.ClassId=c.ClassId AND b.BookingDate=CAST(GETDATE() AS date) AND b.Status='Записан') AS Записано
                  FROM dbo.[3FitnessClasses] c INNER JOIN dbo.[3Trainers] t ON t.TrainerId=c.TrainerId ORDER BY c.WeekDay,c.StartTime").DefaultView;
        }

        private void LoadClients(string search = "")
        {
            string sql = @"SELECT c.ClientId AS Код, c.FullName AS ФИО, c.Phone AS Телефон, c.BirthDate AS ДатаРождения,
                           ISNULL(mt.TypeName,'Без абонемента') AS Абонемент
                           FROM dbo.[3Clients] c
                           OUTER APPLY (SELECT TOP 1 m.MembershipTypeId FROM dbo.[3ClientMemberships] cm
                             INNER JOIN dbo.[3MembershipTypes] m ON m.MembershipTypeId=cm.MembershipTypeId
                             WHERE cm.ClientId=c.ClientId AND cm.Status='Активен' ORDER BY cm.EndDate DESC) x
                           LEFT JOIN dbo.[3MembershipTypes] mt ON mt.MembershipTypeId=x.MembershipTypeId
                           WHERE (@search='' OR c.FullName LIKE '%' + @search + '%' OR mt.TypeName LIKE '%' + @search + '%')
                           ORDER BY c.FullName";
            ClientsGrid.ItemsSource = Database.Query(sql, Database.P("@search", search)).DefaultView;
            ClientMembershipInput.ItemsSource = Database.Query("SELECT MembershipTypeId,TypeName FROM dbo.[3MembershipTypes] WHERE IsActive=1").DefaultView;
            ClientMembershipInput.DisplayMemberPath = "TypeName";
            ClientMembershipInput.SelectedValuePath = "MembershipTypeId";
        }

        private void LoadTrainers()
        {
            TrainersGrid.ItemsSource = Database.Query("SELECT TrainerId AS Код,FullName AS ФИО,Specialization AS Специализация,Phone AS Телефон FROM dbo.[3Trainers] ORDER BY FullName").DefaultView;
            ClassTrainerInput.ItemsSource = Database.Query("SELECT TrainerId,FullName FROM dbo.[3Trainers] WHERE IsActive=1 ORDER BY FullName").DefaultView;
            ClassTrainerInput.DisplayMemberPath = "FullName";
            ClassTrainerInput.SelectedValuePath = "TrainerId";
        }

        private void LoadClasses()
        {
            ClassesGrid.ItemsSource = Database.Query(
                @"SELECT c.ClassId AS Код,c.ClassName AS Занятие,t.FullName AS Тренер,c.WeekDay AS День,
                         CONVERT(varchar(5),c.StartTime,108) AS Время,c.Capacity AS Мест,c.IsActive AS Активно
                  FROM dbo.[3FitnessClasses] c JOIN dbo.[3Trainers] t ON t.TrainerId=c.TrainerId ORDER BY c.WeekDay,c.StartTime").DefaultView;
            BookingClassInput.ItemsSource = Database.Query(
                @"SELECT c.ClassId, CONCAT(c.ClassName,' — ',t.FullName,' / ',c.WeekDay,' ',CONVERT(varchar(5),c.StartTime,108)) AS ClassLabel
                  FROM dbo.[3FitnessClasses] c JOIN dbo.[3Trainers] t ON t.TrainerId=c.TrainerId WHERE c.IsActive=1 ORDER BY c.WeekDay,c.StartTime").DefaultView;
            BookingClassInput.DisplayMemberPath = "ClassLabel";
            BookingClassInput.SelectedValuePath = "ClassId";
        }

        private void LoadBookings()
        {
            string clientWhere = _user != null && _user.Role == "Client" ? " AND b.ClientId=" + _user.ClientId.Value : "";
            string trainerWhere = _user != null && _user.Role == "Trainer" ? " AND c.TrainerId=" + _user.TrainerId.Value : "";
            string sql = @"SELECT b.BookingId AS Код,b.BookingDate AS Дата,cl.FullName AS Клиент,c.ClassName AS Занятие,
                           t.FullName AS Тренер,c.WeekDay AS День,CONVERT(varchar(5),c.StartTime,108) AS Время,b.Status AS Статус
                           FROM dbo.[3Bookings] b JOIN dbo.[3Clients] cl ON cl.ClientId=b.ClientId
                           JOIN dbo.[3FitnessClasses] c ON c.ClassId=b.ClassId JOIN dbo.[3Trainers] t ON t.TrainerId=c.TrainerId
                           WHERE 1=1 " + clientWhere + trainerWhere + " ORDER BY b.BookingDate DESC";
            BookingsGrid.ItemsSource = Database.Query(sql).DefaultView;
            BookingClientInput.ItemsSource = Database.Query("SELECT ClientId,FullName FROM dbo.[3Clients] ORDER BY FullName").DefaultView;
            BookingClientInput.DisplayMemberPath = "FullName";
            BookingClientInput.SelectedValuePath = "ClientId";
        }

        private void LoadAttendance()
        {
            AttendanceGrid.ItemsSource = Database.Query(
                @"SELECT b.BookingId AS Код,b.BookingDate AS Дата,cl.FullName AS Клиент,c.ClassName AS Занятие,
                  t.FullName AS Тренер,ISNULL(a.IsPresent,0) AS Посещение,a.MarkedAt AS Отмечено
                  FROM dbo.[3Bookings] b JOIN dbo.[3Clients] cl ON cl.ClientId=b.ClientId
                  JOIN dbo.[3FitnessClasses] c ON c.ClassId=b.ClassId JOIN dbo.[3Trainers] t ON t.TrainerId=c.TrainerId
                  LEFT JOIN dbo.[3Attendance] a ON a.BookingId=b.BookingId
                  WHERE b.Status='Записан' AND (@trainerId IS NULL OR c.TrainerId=@trainerId)
                  ORDER BY b.BookingDate DESC",
                Database.P("@trainerId", _user != null && _user.Role == "Trainer" ? (object)_user.TrainerId.Value : DBNull.Value)).DefaultView;
        }

        private void LoadMemberships()
        {
            MembershipsGrid.ItemsSource = Database.Query(
                @"SELECT cm.ClientMembershipId AS Код,c.FullName AS Клиент,mt.TypeName AS Абонемент,
                  cm.StartDate AS Начало,cm.EndDate AS Окончание,cm.Status AS Статус
                  FROM dbo.[3ClientMemberships] cm JOIN dbo.[3Clients] c ON c.ClientId=cm.ClientId
                  JOIN dbo.[3MembershipTypes] mt ON mt.MembershipTypeId=cm.MembershipTypeId
                  WHERE (@clientId IS NULL OR cm.ClientId=@clientId) ORDER BY cm.EndDate DESC",
                Database.P("@clientId", _user != null && _user.Role == "Client" ? (object)_user.ClientId.Value : DBNull.Value)).DefaultView;
            MembershipClientInput.ItemsSource = Database.Query("SELECT ClientId,FullName FROM dbo.[3Clients] ORDER BY FullName").DefaultView;
            MembershipClientInput.DisplayMemberPath = "FullName";
            MembershipClientInput.SelectedValuePath = "ClientId";
            MembershipTypeInput.ItemsSource = Database.Query("SELECT MembershipTypeId,TypeName FROM dbo.[3MembershipTypes] WHERE IsActive=1").DefaultView;
            MembershipTypeInput.DisplayMemberPath = "TypeName";
            MembershipTypeInput.SelectedValuePath = "MembershipTypeId";
            PaymentMembershipInput.ItemsSource = Database.Query(
                @"SELECT cm.ClientMembershipId, CONCAT(c.FullName,' • ',mt.TypeName,' • ',CONVERT(varchar(10),cm.StartDate,104)) AS PaymentLabel
                  FROM dbo.[3ClientMemberships] cm JOIN dbo.[3Clients] c ON c.ClientId=cm.ClientId
                  JOIN dbo.[3MembershipTypes] mt ON mt.MembershipTypeId=cm.MembershipTypeId ORDER BY cm.StartDate DESC").DefaultView;
            PaymentMembershipInput.DisplayMemberPath = "PaymentLabel";
            PaymentMembershipInput.SelectedValuePath = "ClientMembershipId";
        }

        private void LoadPayments()
        {
            PaymentsGrid.ItemsSource = Database.Query(
                @"SELECT p.PaymentId AS Код,c.FullName AS Клиент,mt.TypeName AS Абонемент,p.Amount AS Сумма,
                  p.PaymentDate AS Дата,p.PaymentMethod AS Способ,p.Notes AS Примечание
                  FROM dbo.[3Payments] p JOIN dbo.[3ClientMemberships] cm ON cm.ClientMembershipId=p.ClientMembershipId
                  JOIN dbo.[3Clients] c ON c.ClientId=cm.ClientId JOIN dbo.[3MembershipTypes] mt ON mt.MembershipTypeId=cm.MembershipTypeId
                  ORDER BY p.PaymentDate DESC").DefaultView;
        }

        private void Navigate_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button != null) ShowView(Convert.ToString(button.Tag));
        }

        private void ShowView(string name)
        {
            HomeView.Visibility = Visibility.Collapsed;
            ClientsView.Visibility = Visibility.Collapsed;
            TrainersView.Visibility = Visibility.Collapsed;
            ClassesView.Visibility = Visibility.Collapsed;
            BookingsView.Visibility = Visibility.Collapsed;
            AttendanceView.Visibility = Visibility.Collapsed;
            MembershipsView.Visibility = Visibility.Collapsed;
            PaymentsView.Visibility = Visibility.Collapsed;
            ReportsView.Visibility = Visibility.Collapsed;

            FrameworkElement view = null;
            switch (name)
            {
                case "Home": view = HomeView; PageTitle.Text = "Главная"; PageSubtitle.Text = "Краткая статистика и расписание"; break;
                case "Clients": view = ClientsView; PageTitle.Text = "Клиенты"; PageSubtitle.Text = "Карточки клиентов и поиск по ФИО / абонементу"; break;
                case "Trainers": view = TrainersView; PageTitle.Text = "Тренеры"; PageSubtitle.Text = "Управление тренерским составом"; break;
                case "Classes": view = ClassesView; PageTitle.Text = "Занятия"; PageSubtitle.Text = "Групповые занятия, тренеры и вместимость"; break;
                case "Bookings": view = BookingsView; PageTitle.Text = "Записи"; PageSubtitle.Text = "Запись клиентов на занятия"; break;
                case "Attendance": view = AttendanceView; PageTitle.Text = "Посещаемость"; PageSubtitle.Text = "Отметка присутствия клиентов"; break;
                case "Memberships": view = MembershipsView; PageTitle.Text = "Абонементы"; PageSubtitle.Text = "Оформление и контроль сроков"; break;
                case "Payments": view = PaymentsView; PageTitle.Text = "Оплаты"; PageSubtitle.Text = "История оплат абонементов"; break;
                case "Reports": view = ReportsView; PageTitle.Text = "Отчёты"; PageSubtitle.Text = "Посещаемость за выбранный период"; break;
            }
            if (view != null) view.Visibility = Visibility.Visible;
        }

        private void AddClient_Click(object sender, RoutedEventArgs e)
        {
            if (_user.Role != "Admin") return;
            if (string.IsNullOrWhiteSpace(ClientNameInput.Text) || string.IsNullOrWhiteSpace(ClientPhoneInput.Text) || ClientBirthInput.SelectedDate == null)
            { MessageBox.Show("Заполните ФИО, телефон и дату рождения."); return; }
            try
            {
                int newClientId = Convert.ToInt32(Database.Scalar(
                    "INSERT INTO dbo.[3Clients](FullName,Phone,BirthDate) VALUES(@n,@p,@b); SELECT SCOPE_IDENTITY();",
                    Database.P("@n",ClientNameInput.Text.Trim()), Database.P("@p",ClientPhoneInput.Text.Trim()), Database.P("@b",ClientBirthInput.SelectedDate.Value.Date)));
                if (ClientMembershipInput.SelectedValue != null)
                {
                    Database.Execute("INSERT INTO dbo.[3ClientMemberships](ClientId,MembershipTypeId,StartDate,EndDate,Status) VALUES(@c,@m,CAST(GETDATE() AS date),DATEADD(month,1,CAST(GETDATE() AS date)),'Активен')",
                        Database.P("@c",newClientId), Database.P("@m",ClientMembershipInput.SelectedValue));
                }
                ClientNameInput.Clear(); ClientPhoneInput.Clear(); LoadClients(); LoadBookings(); LoadMemberships(); LoadHome();
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void ClientSearch_Click(object sender, RoutedEventArgs e) => LoadClients(ClientSearch.Text.Trim());
        private void ClientReset_Click(object sender, RoutedEventArgs e) { ClientSearch.Clear(); LoadClients(); }

        private void AddTrainer_Click(object sender, RoutedEventArgs e)
        {
            if (_user.Role != "Admin") return;
            if (string.IsNullOrWhiteSpace(TrainerNameInput.Text) || string.IsNullOrWhiteSpace(TrainerSpecializationInput.Text))
            { MessageBox.Show("Укажите ФИО и специализацию."); return; }
            try
            {
                Database.Execute("INSERT INTO dbo.[3Trainers](FullName,Specialization,Phone) VALUES(@n,@s,@p)",
                    Database.P("@n",TrainerNameInput.Text.Trim()),Database.P("@s",TrainerSpecializationInput.Text.Trim()),Database.P("@p",TrainerPhoneInput.Text.Trim()));
                TrainerNameInput.Clear(); TrainerSpecializationInput.Clear(); TrainerPhoneInput.Clear(); LoadTrainers(); LoadClasses(); LoadHome();
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void DeleteTrainer_Click(object sender, RoutedEventArgs e)
        {
            if (_user.Role != "Admin") return;
            if (TrainersGrid.SelectedItem == null) { MessageBox.Show("Выберите тренера."); return; }
            int id = Convert.ToInt32(((DataRowView)TrainersGrid.SelectedItem)["Код"]);
            if (MessageBox.Show("Удалить выбранного тренера?","Подтверждение",MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try { Database.Execute("DELETE FROM dbo.[3Trainers] WHERE TrainerId=@id",Database.P("@id",id)); LoadTrainers(); LoadClasses(); }
            catch (Exception ex) { ShowError(ex); }
        }

        private void AddClass_Click(object sender, RoutedEventArgs e)
        {
            if (_user.Role != "Admin") return;
            int capacity;
            if (string.IsNullOrWhiteSpace(ClassNameInput.Text) || ClassTrainerInput.SelectedValue == null ||
                ClassDayInput.SelectedItem == null || !TimeSpan.TryParse(ClassTimeInput.Text,out var time) ||
                !int.TryParse(ClassCapacityInput.Text,out capacity) || capacity < 1)
            { MessageBox.Show("Проверьте название, тренера, день, время (HH:mm) и вместимость."); return; }
            try
            {
                Database.Execute("INSERT INTO dbo.[3FitnessClasses](ClassName,TrainerId,WeekDay,StartTime,Capacity) VALUES(@n,@t,@d,@time,@cap)",
                    Database.P("@n",ClassNameInput.Text.Trim()),Database.P("@t",ClassTrainerInput.SelectedValue),
                    Database.P("@d",ClassDayInput.SelectedItem),Database.P("@time",time),Database.P("@cap",capacity));
                ClassNameInput.Clear(); ClassTimeInput.Clear(); ClassCapacityInput.Clear(); LoadClasses(); LoadBookings(); LoadHome();
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void DeleteClass_Click(object sender, RoutedEventArgs e)
        {
            if (_user.Role != "Admin") return;
            if (ClassesGrid.SelectedItem == null) { MessageBox.Show("Выберите занятие."); return; }
            int id = Convert.ToInt32(((DataRowView)ClassesGrid.SelectedItem)["Код"]);
            try { Database.Execute("UPDATE dbo.[3FitnessClasses] SET IsActive=0 WHERE ClassId=@id",Database.P("@id",id)); LoadClasses(); }
            catch (Exception ex) { ShowError(ex); }
        }

        private void AddBooking_Click(object sender, RoutedEventArgs e)
        {
            int clientId = _user.Role == "Client" ? _user.ClientId.Value :
                (BookingClientInput.SelectedValue == null ? 0 : Convert.ToInt32(BookingClientInput.SelectedValue));
            if (clientId == 0 || BookingClassInput.SelectedValue == null || BookingDateInput.SelectedDate == null)
            { MessageBox.Show("Выберите клиента, занятие и дату."); return; }
            try
            {
                Database.Execute("INSERT INTO dbo.[3Bookings](ClientId,ClassId,BookingDate,Status) VALUES(@c,@class,@date,'Записан')",
                    Database.P("@c",clientId),Database.P("@class",BookingClassInput.SelectedValue),Database.P("@date",BookingDateInput.SelectedDate.Value.Date));
                LoadBookings(); LoadAttendance();
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void CancelBooking_Click(object sender, RoutedEventArgs e)
        {
            if (BookingsGrid.SelectedItem == null) { MessageBox.Show("Выберите запись."); return; }
            int id = Convert.ToInt32(((DataRowView)BookingsGrid.SelectedItem)["Код"]);
            try { Database.Execute("UPDATE dbo.[3Bookings] SET Status='Отменен' WHERE BookingId=@id",Database.P("@id",id)); LoadBookings(); LoadAttendance(); }
            catch (Exception ex) { ShowError(ex); }
        }

        private void MarkAttendance(bool present)
        {
            if (AttendanceGrid.SelectedItem == null) { MessageBox.Show("Выберите запись в таблице."); return; }
            int bookingId = Convert.ToInt32(((DataRowView)AttendanceGrid.SelectedItem)["Код"]);
            try
            {
                Database.Execute(
                    @"IF EXISTS(SELECT 1 FROM dbo.[3Attendance] WHERE BookingId=@id)
                      UPDATE dbo.[3Attendance] SET IsPresent=@present,MarkedAt=GETDATE(),MarkedByUserId=@user WHERE BookingId=@id
                      ELSE INSERT INTO dbo.[3Attendance](BookingId,IsPresent,MarkedAt,MarkedByUserId) VALUES(@id,@present,GETDATE(),@user)",
                    Database.P("@id",bookingId),Database.P("@present",present),Database.P("@user",_user.UserId));
                LoadAttendance();
            }
            catch (Exception ex) { ShowError(ex); }
        }
        private void MarkPresent_Click(object sender, RoutedEventArgs e) => MarkAttendance(true);
        private void MarkAbsent_Click(object sender, RoutedEventArgs e) => MarkAttendance(false);

        private void AddMembership_Click(object sender, RoutedEventArgs e)
        {
            if (_user.Role != "Admin") return;
            if (MembershipClientInput.SelectedValue == null || MembershipTypeInput.SelectedValue == null ||
                MembershipStartInput.SelectedDate == null || MembershipEndInput.SelectedDate == null ||
                MembershipEndInput.SelectedDate <= MembershipStartInput.SelectedDate)
            { MessageBox.Show("Проверьте клиента, тип абонемента и даты."); return; }
            try
            {
                Database.Execute("INSERT INTO dbo.[3ClientMemberships](ClientId,MembershipTypeId,StartDate,EndDate,Status) VALUES(@c,@m,@s,@e,'Активен')",
                    Database.P("@c",MembershipClientInput.SelectedValue),Database.P("@m",MembershipTypeInput.SelectedValue),
                    Database.P("@s",MembershipStartInput.SelectedDate.Value.Date),Database.P("@e",MembershipEndInput.SelectedDate.Value.Date));
                LoadMemberships(); LoadClients(); LoadHome();
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void AddPayment_Click(object sender, RoutedEventArgs e)
        {
            decimal amount;
            if (PaymentMembershipInput.SelectedValue == null || !decimal.TryParse(PaymentAmountInput.Text,out amount) || amount <= 0)
            { MessageBox.Show("Выберите абонемент и укажите положительную сумму."); return; }
            try
            {
                Database.Execute("INSERT INTO dbo.[3Payments](ClientMembershipId,Amount,PaymentDate,PaymentMethod) VALUES(@m,@a,GETDATE(),@method)",
                    Database.P("@m",PaymentMembershipInput.SelectedValue),Database.P("@a",amount),Database.P("@method",PaymentMethodInput.SelectedItem));
                PaymentAmountInput.Clear(); LoadPayments();
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void Report_Click(object sender, RoutedEventArgs e)
        {
            if (ReportStart.SelectedDate == null || ReportEnd.SelectedDate == null || ReportEnd.SelectedDate < ReportStart.SelectedDate)
            { MessageBox.Show("Укажите корректный период."); return; }
            try
            {
                _lastReport = Database.Query(
                    @"SELECT c.FullName AS Клиент,fc.ClassName AS Занятие,t.FullName AS Тренер,b.BookingDate AS Дата,
                      CASE WHEN a.IsPresent=1 THEN 'Посетил' WHEN a.IsPresent=0 AND a.BookingId IS NOT NULL THEN 'Не посетил' ELSE 'Не отмечено' END AS Отметка
                      FROM dbo.[3Bookings] b JOIN dbo.[3Clients] c ON c.ClientId=b.ClientId
                      JOIN dbo.[3FitnessClasses] fc ON fc.ClassId=b.ClassId JOIN dbo.[3Trainers] t ON t.TrainerId=fc.TrainerId
                      LEFT JOIN dbo.[3Attendance] a ON a.BookingId=b.BookingId
                      WHERE b.BookingDate BETWEEN @start AND @end AND b.Status<>'Отменен'
                        AND (@trainerId IS NULL OR fc.TrainerId=@trainerId)
                      ORDER BY b.BookingDate,c.FullName",
                    Database.P("@start",ReportStart.SelectedDate.Value.Date),Database.P("@end",ReportEnd.SelectedDate.Value.Date),
                    Database.P("@trainerId", _user.Role == "Trainer" ? (object)_user.TrainerId.Value : DBNull.Value));
                ReportsGrid.ItemsSource = _lastReport.DefaultView;
                int visited = _lastReport.AsEnumerable().Count(r => Convert.ToString(r["Отметка"]) == "Посетил");
                ReportSummary.Text = "Записей: " + _lastReport.Rows.Count + " • Посещено: " + visited + " • Не отмечено/пропуск: " + (_lastReport.Rows.Count-visited);
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void ExportReport_Click(object sender, RoutedEventArgs e)
        {
            if (_lastReport == null || _lastReport.Rows.Count == 0) { MessageBox.Show("Сначала сформируйте отчет."); return; }
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV файл (*.csv)|*.csv", FileName = "FitnessClub_Report.csv" };
            if (dialog.ShowDialog() != true) return;
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine(string.Join(";", _lastReport.Columns.Cast<DataColumn>().Select(c => c.ColumnName)));
                foreach (DataRow row in _lastReport.Rows)
                    sb.AppendLine(string.Join(";", row.ItemArray.Select(v => "\"" + Convert.ToString(v).Replace("\"","\"\"") + "\"")));
                File.WriteAllText(dialog.FileName, sb.ToString(), Encoding.UTF8);
                MessageBox.Show("Отчет экспортирован.");
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void ShowRegistration_Click(object sender, RoutedEventArgs e)
        {
            LoginPanel.Visibility = Visibility.Collapsed;
            RegistrationPanel.Visibility = Visibility.Visible;
            NewRegistrationCaptcha();
        }
        private void BackToLogin_Click(object sender, RoutedEventArgs e)
        {
            RegistrationPanel.Visibility = Visibility.Collapsed;
            LoginPanel.Visibility = Visibility.Visible;
            NewLoginCaptcha();
        }

        private void Register_Click(object sender, RoutedEventArgs e)
        {
            if (!_registrationCaptcha.Validate(RegCaptchaAnswer.Text))
            { MessageBox.Show("CAPTCHA введена неверно."); NewRegistrationCaptcha(); return; }
            if (string.IsNullOrWhiteSpace(RegName.Text) || string.IsNullOrWhiteSpace(RegPhone.Text) ||
                RegBirth.SelectedDate == null || string.IsNullOrWhiteSpace(RegLogin.Text) || RegPassword.Password.Length < 8)
            { MessageBox.Show("Заполните все поля. Пароль должен содержать минимум 8 символов."); return; }
            if (RegLogin.Text.Trim().Equals("admin",StringComparison.OrdinalIgnoreCase))
            { MessageBox.Show("Этот логин зарезервирован."); return; }
            try
            {
                Database.RegisterClient(RegName.Text.Trim(),RegPhone.Text.Trim(),RegBirth.SelectedDate.Value.Date,RegLogin.Text.Trim(),RegPassword.Password);
                MessageBox.Show("Регистрация завершена. Теперь войдите в систему.");
                BackToLogin_Click(null,null);
                LoginBox.Text = RegLogin.Text.Trim();
            }
            catch (SqlException ex) when (ex.Number == 2627 || ex.Number == 2601)
            { MessageBox.Show("Такой логин уже существует."); }
            catch (Exception ex) { ShowError(ex); }
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_apiServer != null) _apiServer.Dispose();
            base.OnClosed(e);
        }

        private void Logout_Click(object sender, RoutedEventArgs e)
        {
            _user = null;
            AppPanel.Visibility = Visibility.Collapsed;
            LoginPanel.Visibility = Visibility.Visible;
            PasswordBox.Clear();
            NewLoginCaptcha();
        }

        private void ShowError(Exception ex)
        {
            MessageBox.Show("Операция не выполнена.\n" + ex.Message, "Fitness Club", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
