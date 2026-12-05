using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using WinRT.Interop;
using catstume.Categories;
using catstume.Core;
using catstume.Customers;
using catstume.Orders;
using catstume.Orders.UI;
using catstume.Products;
using catstume.Reports;
using catstume.Services;
using catstume.Shared;
using catstume.UI;
using catstume.Core.DTOs;
using catstume.Core.DTOs.Ai;

namespace catstume
{
    public sealed partial class MainWindow : Window
    {
        public static new MainWindow? Current { get; private set; }

        /// <summary>Hiển thị thông báo lỗi dạng thanh trên vùng nội dung dùng chung.</summary>
        public void ShowErrorNotification(string title, string message)
        {
            void Show()
            {
                _errorNotificationTimer.Stop();
                GlobalNotificationBar.Severity = InfoBarSeverity.Error;
                GlobalNotificationBar.Title = string.IsNullOrWhiteSpace(title)
                    ? "Thao tác chưa hoàn tất"
                    : title;
                GlobalNotificationBar.Message = message;
                GlobalNotificationBar.IsOpen = true;
                _errorNotificationTimer.Start();
            }

            if (DispatcherQueue.HasThreadAccess)
                Show();
            else
                DispatcherQueue.TryEnqueue(Show);
        }

        /// <summary>Hiển thị thông báo thành công dạng thanh trên vùng nội dung dùng chung (D14).</summary>
        public void ShowSuccessNotification(string title, string message)
        {
            void Show()
            {
                _errorNotificationTimer.Stop();
                GlobalNotificationBar.Severity = InfoBarSeverity.Success;
                GlobalNotificationBar.Title = string.IsNullOrWhiteSpace(title)
                    ? "Thành công"
                    : title;
                GlobalNotificationBar.Message = message;
                GlobalNotificationBar.IsOpen = true;
                _errorNotificationTimer.Start();
            }

            if (DispatcherQueue.HasThreadAccess)
                Show();
            else
                DispatcherQueue.TryEnqueue(Show);
        }

        private Button? _activeNavButton;
        private readonly List<Button> _navButtons = new();
        private readonly DispatcherQueueTimer _errorNotificationTimer;
        private Guid? _activeChatUserId;

        public MainWindow()
        {
            Current = this;
            InitializeComponent();
            _errorNotificationTimer = DispatcherQueue.CreateTimer();
            _errorNotificationTimer.Interval = TimeSpan.FromSeconds(3);
            _errorNotificationTimer.IsRepeating = false;
            _errorNotificationTimer.Tick += (_, _) => GlobalNotificationBar.IsOpen = false;

            try
            {
                IntPtr hWnd = WindowNative.GetWindowHandle(this);
                WindowId windowId = Win32Interop.GetWindowIdFromWindow(hWnd);
                AppWindow appWindow = AppWindow.GetFromWindowId(windowId);
                var displayArea = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary);
                int w = Math.Min(1780, displayArea.WorkArea.Width);
                int h = Math.Min(1040, displayArea.WorkArea.Height);
                appWindow?.MoveAndResize(new RectInt32(
                    displayArea.WorkArea.X + (displayArea.WorkArea.Width - w) / 2,
                    displayArea.WorkArea.Y + (displayArea.WorkArea.Height - h) / 2,
                    w,
                    h));
            }
            catch
            {
                // Fallback to default desktop window size
            }

            RootGrid.Loaded += RootGrid_Loaded;
        }

        /// <summary>Khởi tạo điều hướng và dữ liệu giao diện sau khi cửa sổ đã được nạp.</summary>
        private async void RootGrid_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                _navButtons.AddRange(new[] {
                    NavDashboard, NavCategories, NavProducts, NavCustomers, NavOrders, NavInventory, NavReports, NavUsers
                });
                _activeNavButton = NavDashboard;

                // Attach iOS Clean Glass elevation shadows (Moderate Depth)
                ProductCardFactory.AttachGlassElevation(HeaderGlassBorder, 8f);
                ProductCardFactory.AttachGlassElevation(SidebarGlassBorder, 8f);
                ProductCardFactory.AttachGlassElevation(AiChatDrawerGlassPanel, 16f);

                // Attach real 3D Tactile Push-Button mechanics (Moderate Elevation)
                ProductCardFactory.AttachTactilePress(HeaderAiButton, 2.0, 6f);
                ProductCardFactory.AttachTactilePress(AdminProfileBtn, 2.0, 6f);
                ProductCardFactory.AttachTactilePress(AiChatSendBtn, 2.0, 6f);
                ProductCardFactory.AttachTactilePress(AiDrawerCloseBtn, 1.8, 6f);
                ProductCardFactory.AttachTactilePress(AiClearHistoryBtn, 1.8, 6f);

                // Lắng nghe thay đổi trạng thái xác thực và phiên làm việc
                AuthService.Instance.CurrentUserChanged += user =>
                {
                    DispatcherQueue.TryEnqueue(() => UpdateUserProfileUI(user));
                };

                ApiClient.Instance.UnauthorizedOccurred += () =>
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        ToggleAiChatDrawer(false);
                        ShowErrorNotification("Phiên làm việc hết hạn", "Mã xác thực không hợp lệ hoặc đã hết hạn. Vui lòng đăng nhập lại.");
                        UpdateUserProfileUI(null);
                        NavigateToTag("Login");
                    });
                };

                ApiClient.Instance.ForbiddenOccurred += (detail) =>
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        string message = string.IsNullOrWhiteSpace(detail)
                            ? "Bạn không có quyền thực hiện chức năng này theo chính sách bảo mật RBAC (403 Forbidden)."
                            : detail;
                        ShowErrorNotification("Từ chối truy cập (403)", message);
                    });
                };

                string? explicitPage = Environment.GetEnvironmentVariable("CATSTUME_PAGE");
                if (!string.IsNullOrWhiteSpace(explicitPage))
                {
                    NavigateToTag(explicitPage);
                }
                else
                {
                    // Thử tự động đăng nhập từ bộ nhớ an toàn DPAPI
                    bool autoLoggedIn = await AuthService.Instance.TryAutoLoginAsync();
                    if (autoLoggedIn && AuthService.Instance.CurrentUser != null)
                    {
                        UpdateUserProfileUI(AuthService.Instance.CurrentUser);
                        NavigateToTag("Dashboard");
                    }
                    else
                    {
                        UpdateUserProfileUI(null);
                        NavigateToTag("Login");
                    }
                }

                string? screenshotPath = Environment.GetEnvironmentVariable("CATSTUME_SCREENSHOT");
                if (!string.IsNullOrWhiteSpace(screenshotPath))
                {
                    await Task.Delay(900);
                    await CaptureWindowScreenshotAsync(screenshotPath);
                    Application.Current.Exit();
                }
            }
            catch (Exception ex)
            {
                File.WriteAllText("navigation_error.txt", ex.ToString());
            }
        }

        private async Task CaptureWindowScreenshotAsync(string outputPath)
        {
            try
            {
                var rtb = new RenderTargetBitmap();
                await rtb.RenderAsync(RootGrid);
                var pixelBuffer = await rtb.GetPixelsAsync();
                byte[] pixels = pixelBuffer.ToArray();

                string? dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                using var fileStream = File.Open(outputPath, FileMode.Create, FileAccess.ReadWrite);
                using var randomAccessStream = fileStream.AsRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, randomAccessStream);
                encoder.SetPixelData(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied,
                    (uint)rtb.PixelWidth,
                    (uint)rtb.PixelHeight,
                    96.0,
                    96.0,
                    pixels);
                await encoder.FlushAsync();
            }
            catch (Exception ex)
            {
                File.WriteAllText("screenshot_error.txt", ex.ToString());
            }
        }

        public void NavigateToTag(string tag, string? categoryCode = null)
        {
            // Kiểm tra phân quyền truy cập trang theo vai trò người dùng (RBAC UI Layer)
            string? currentRole = AuthService.Instance.CurrentUser?.Role;
            if (!CanUserAccessPage(currentRole, tag))
            {
                string roleText = !string.IsNullOrEmpty(currentRole) ? GetRoleDisplayName(currentRole) : "Chưa đăng nhập";
                ShowErrorNotification("Từ chối truy cập", $"Vai trò '{roleText}' không có quyền truy cập chức năng này.");
                return;
            }

            UpdateHeaderMode(tag);

            switch (tag)
            {
                case "Dashboard":
                    SetActiveNavButton(NavDashboard);
                    ContentFrame.Navigate(typeof(DashboardPage));
                    break;
                case "Categories":
                    SetActiveNavButton(NavCategories);
                    ContentFrame.Navigate(typeof(CategoriesPage));
                    break;
                case "Products":
                    SetActiveNavButton(NavProducts);
                    ContentFrame.Navigate(typeof(ProductPage));
                    break;
                case "Customers":
                    SetActiveNavButton(NavCustomers);
                    ContentFrame.Navigate(typeof(CustomerPage));
                    break;
                case "Orders":
                case "OrderList":
                case "AdminOrders":
                    SetActiveNavButton(NavOrders);
                    ContentFrame.Navigate(typeof(OrdersPage));
                    break;
                case "CreateOrder":
                    SetActiveNavButton(NavOrders);
                    ContentFrame.Navigate(typeof(CreateOrderPage));
                    break;
                case "Inventory":
                    SetActiveNavButton(NavInventory);
                    ContentFrame.Navigate(typeof(InventoryPage));
                    break;
                case "Reports":
                    SetActiveNavButton(NavReports);
                    ContentFrame.Navigate(typeof(ReportsPage));
                    break;
                case "Users":
                    SetActiveNavButton(NavUsers);
                    ContentFrame.Navigate(typeof(catstume.Users.UsersPage));
                    break;
                case "Login":
                    SetActiveNavButton(null);
                    ContentFrame.Navigate(typeof(LoginPage));
                    break;
                default:
                    SetActiveNavButton(NavDashboard);
                    ContentFrame.Navigate(typeof(DashboardPage));
                    break;
            }
        }

        private void UpdateHeaderMode(string tag)
        {
            bool isLogin = tag == "Login";
            AdminDbStatusBadge.Visibility = isLogin ? Visibility.Collapsed : Visibility.Visible;
            HeaderAiButton.Visibility = isLogin ? Visibility.Collapsed : Visibility.Visible;
            AdminProfileBtn.Visibility = isLogin ? Visibility.Collapsed : Visibility.Visible;
            SidebarGlassBorder.Visibility = isLogin ? Visibility.Collapsed : Visibility.Visible;
            SidebarColumn.Width = isLogin ? new GridLength(0) : new GridLength(220);
        }

        private void NavButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button clickedButton) return;
            var tag = clickedButton.Tag?.ToString() ?? "Dashboard";
            NavigateToTag(tag);
        }

        private void LogoButton_Click(object sender, RoutedEventArgs e)
        {
            if (AuthService.Instance.CurrentUser != null)
            {
                NavigateToTag("Dashboard");
            }
            else
            {
                NavigateToTag("Login");
            }
        }

        private void SetActiveNavButton(Button? activeButton)
        {
            foreach (var btn in _navButtons)
            {
                if (activeButton != null && btn == activeButton)
                {
                    btn.Style = (Style)Application.Current.Resources["CatstumeNavButtonActive"];
                    _activeNavButton = btn;
                }
                else
                {
                    btn.Style = (Style)Application.Current.Resources["CatstumeNavButton"];
                }
            }

            if (activeButton == null)
            {
                _activeNavButton = null;
            }
        }

        public void OnLoginSuccess(UserDto user)
        {
            UpdateUserProfileUI(user);
            ShowSuccessNotification("Đăng nhập thành công", $"Xin chào {user.FullName} ({user.Role})!");
            NavigateToTag("Dashboard");
        }

        public void UpdateUserProfileUI(UserDto? user)
        {
            if (user != null)
            {
                string initials = GetInitials(user.FullName, user.Username);
                AdminAvatarInitials.Text = initials;
                AdminProfileName.Text = user.FullName;
                AdminProfileRole.Text = GetRoleDisplayName(user.Role);

                FlyoutFullName.Text = user.FullName;
                FlyoutUsername.Text = "@" + user.Username;
                FlyoutRole.Text = $"Vai trò: {GetRoleDisplayName(user.Role)} ({user.Role})";
                FlyoutChangePassBtn.Visibility = Visibility.Visible;
                FlyoutLogoutBtn.Visibility = Visibility.Visible;
                FlyoutLoginBtn.Visibility = Visibility.Collapsed;

                // Phân quyền hiển thị Menu Sidebar theo vai trò (D11 RBAC Menu)
                ApplyRoleBasedMenuVisibility(user.Role);
            }
            else
            {
                AdminAvatarInitials.Text = "?";
                AdminProfileName.Text = "Chưa đăng nhập";
                AdminProfileRole.Text = "Khách vãng lai";

                FlyoutFullName.Text = "Chưa đăng nhập";
                FlyoutUsername.Text = "Nhấn để đăng nhập";
                FlyoutRole.Text = "";
                FlyoutChangePassBtn.Visibility = Visibility.Collapsed;
                FlyoutLogoutBtn.Visibility = Visibility.Collapsed;
                FlyoutLoginBtn.Visibility = Visibility.Visible;

                // Ẩn menu nghiệp vụ nội bộ khi chưa đăng nhập
                ApplyRoleBasedMenuVisibility(null);
            }

            // Đồng bộ vai trò trên header của AI Chat Drawer
            AiDrawerRoleBadge.Text = user != null ? $"Vai trò: {user.Role}" : "Khách";

            // D13/D14 User Session Isolation: Khi đăng xuất hoặc chuyển đổi sang tài khoản khác,
            // bắt buộc phải xóa sạch hội thoại cũ để tránh rò rỉ dữ liệu nhạy cảm giữa các vai trò (RBAC)
            // và ngăn chặn nhiễm bẩn ngữ cảnh (context poisoning).
            Guid? newUserId = user?.Id;
            if (user == null)
            {
                _activeChatUserId = null;
                ResetAiChatSession();
            }
            else if (_activeChatUserId != newUserId)
            {
                _activeChatUserId = newUserId;
                ResetAiChatSession();
            }
            else if (AiChatMessagesPanel.Children.Count <= 1)
            {
                RenderAiWelcomeMessage();
            }
        }

        /// <summary>
        /// Phân quyền ẩn / hiện các nút trên thanh Menu Sidebar theo ma trận 4 vai trò.
        /// </summary>
        private void ApplyRoleBasedMenuVisibility(string? role)
        {
            if (string.IsNullOrEmpty(role))
            {
                SidebarAdminSectionTitle.Visibility = Visibility.Collapsed;
                NavDashboard.Visibility = Visibility.Collapsed;
                NavCategories.Visibility = Visibility.Collapsed;
                NavProducts.Visibility = Visibility.Collapsed;
                NavCustomers.Visibility = Visibility.Collapsed;
                NavOrders.Visibility = Visibility.Collapsed;
                NavInventory.Visibility = Visibility.Collapsed;
                NavReports.Visibility = Visibility.Collapsed;
                NavUsers.Visibility = Visibility.Collapsed;
                return;
            }

            // Cập nhật nhãn phân hệ phù hợp với vai trò người đăng nhập
            SidebarAdminSectionTitle.Visibility = Visibility.Visible;
            SidebarAdminSectionTitle.Text = role switch
            {
                "Admin" => "QUẢN TRỊ VIÊN",
                "Manager" => "QUẢN LÝ CỬA HÀNG",
                "Sales" => "NHÂN VIÊN BÁN HÀNG",
                "Warehouse" => "BỘ PHẬN KHO HÀNG",
                _ => "HỆ THỐNG QUẢN LÝ"
            };

            // Dashboard, Categories, Products, Orders: cả 4 vai trò đều thấy
            NavDashboard.Visibility = Visibility.Visible;
            NavCategories.Visibility = Visibility.Visible;
            NavProducts.Visibility = Visibility.Visible;
            NavOrders.Visibility = Visibility.Visible;

            // Khách hàng: Admin, Manager, Sales (Thủ kho Warehouse không có quyền -> Ẩn theo ma trận phân quyền)
            NavCustomers.Visibility = (role == "Admin" || role == "Manager" || role == "Sales")
                ? Visibility.Visible : Visibility.Collapsed;

            // Tồn kho: Admin, Manager, Warehouse (Nhân viên Sales không quản lý kho -> Ẩn theo ma trận phân quyền)
            NavInventory.Visibility = (role == "Admin" || role == "Manager" || role == "Warehouse")
                ? Visibility.Visible : Visibility.Collapsed;

            // Báo cáo / Thống kê: Admin, Manager, Sales (Sales xem báo cáo cá nhân; Thủ kho không có quyền -> Ẩn theo ma trận phân quyền)
            NavReports.Visibility = (role == "Admin" || role == "Manager" || role == "Sales")
                ? Visibility.Visible : Visibility.Collapsed;

            // Người dùng (U13): Chỉ Admin mới thấy menu này (Manager, Sales, Warehouse đều bị ẩn)
            NavUsers.Visibility = (role == "Admin")
                ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// Kiểm tra quyền truy cập trang theo vai trò (Ngăn chặn điều hướng trái phép tại Client).
        /// </summary>
        public static bool CanUserAccessPage(string? role, string tag)
        {
            if (tag == "Login")
            {
                return true;
            }

            if (string.IsNullOrEmpty(role))
            {
                return false;
            }

            return tag switch
            {
                "Dashboard" => true,
                "Categories" => true,
                "Products" => true,
                "Orders" or "OrderList" or "AdminOrders" or "CreateOrder" => true,
                "Customers" => role == "Admin" || role == "Manager" || role == "Sales",
                "Inventory" => role == "Admin" || role == "Manager" || role == "Warehouse",
                "Reports" => role == "Admin" || role == "Manager" || role == "Sales",
                "Users" => role == "Admin",
                _ => false
            };
        }

        private static string GetInitials(string fullName, string username)
        {
            if (!string.IsNullOrWhiteSpace(fullName))
            {
                var parts = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    return $"{char.ToUpper(parts[0][0])}{char.ToUpper(parts[^1][0])}";
                }
                else if (parts.Length == 1 && parts[0].Length > 0)
                {
                    return parts[0].Length >= 2
                        ? parts[0].Substring(0, 2).ToUpper()
                        : parts[0].ToUpper();
                }
            }

            if (!string.IsNullOrWhiteSpace(username))
            {
                return username.Length >= 2
                    ? username.Substring(0, 2).ToUpper()
                    : username.ToUpper();
            }

            return "CT";
        }

        private static string GetRoleDisplayName(string role)
        {
            return role switch
            {
                "Admin" => "Quản trị viên",
                "Manager" => "Quản lý cửa hàng",
                "Sales" => "Nhân viên bán hàng",
                "Warehouse" => "Nhân viên kho",
                _ => role
            };
        }

        private async void OnFlyoutChangePassClick(object sender, RoutedEventArgs e)
        {
            if (this.Content?.XamlRoot == null) return;

            var dialog = new ChangePasswordDialog
            {
                XamlRoot = this.Content.XamlRoot
            };
            await dialog.ShowAsync();
        }

        private async void OnFlyoutLogoutClick(object sender, RoutedEventArgs e)
        {
            ToggleAiChatDrawer(false);
            await AuthService.Instance.LogoutAsync();
            UpdateUserProfileUI(null);
            ShowSuccessNotification("Đã đăng xuất", "Bạn đã đăng xuất khỏi hệ thống an toàn.");
            NavigateToTag("Login");
        }

        private void OnFlyoutLoginClick(object sender, RoutedEventArgs e)
        {
            NavigateToTag("Login");
        }

        #region D13 - AI Chat Assistant Drawer Logic

        public void ToggleAiChatDrawer(bool? forceOpen = null)
        {
            bool show = forceOpen ?? (AiChatDrawerOverlay.Visibility != Visibility.Visible);
            if (show)
            {
                var user = AuthService.Instance.CurrentUser;
                AiDrawerRoleBadge.Text = user != null ? $"Vai trò: {user.Role}" : "Khách";

                if (AiChatMessagesPanel.Children.Count == 0)
                {
                    RenderAiWelcomeMessage();
                }

                DispatcherQueue.TryEnqueue(() => AiChatInputBox.Focus(FocusState.Programmatic));
            }

            AiChatDrawerOverlay.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        private void AiChatToggle_Click(object sender, RoutedEventArgs e)
        {
            ToggleAiChatDrawer();
        }

        private void AiChatClose_Click(object sender, RoutedEventArgs e)
        {
            ToggleAiChatDrawer(false);
        }

        private void AiChatBackdrop_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            ToggleAiChatDrawer(false);
        }

        /// <summary>
        /// D13/D14 - Đặt lại phiên trò chuyện AI khi đăng xuất hoặc đổi tài khoản.
        /// Xóa sạch lịch sử tin nhắn trong bộ nhớ RAM (AiClientService) và giao diện UI (AiChatMessagesPanel),
        /// đồng thời vẽ lại thẻ chào mừng phù hợp theo vai trò người dùng hiện tại.
        /// </summary>
        public void ResetAiChatSession()
        {
            AiClientService.Instance.ClearHistory();
            AiChatMessagesPanel.Children.Clear();
            AiDeniedNoticeBar.IsOpen = false;
            RenderAiWelcomeMessage();
        }

        private void AiClearHistory_Click(object sender, RoutedEventArgs e)
        {
            ResetAiChatSession();
        }

        private async void AiChatSend_Click(object sender, RoutedEventArgs e)
        {
            await SendAiMessageAsync();
        }

        private async void AiChatInputBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                e.Handled = true;
                await SendAiMessageAsync();
            }
        }

        private void RenderAiWelcomeMessage()
        {
            AiChatMessagesPanel.Children.Clear();

            var user = AuthService.Instance.CurrentUser;
            string? role = user?.Role;

            var welcomeCard = new Border
            {
                Background = (Brush)Application.Current.Resources["GlassCardBrush"],
                BorderBrush = (Brush)Application.Current.Resources["Glass3DBorderBrush"],
                BorderThickness = new Thickness(1, 1, 1, 2),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 4, 0, 8)
            };

            var stack = new StackPanel { Spacing = 10 };

            var headerStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            headerStack.Children.Add(new Image
            {
                Source = new SvgImageSource(new Uri("ms-appx:///Assets/Icons/lucky_cat_mascot.svg")),
                Width = 26,
                Height = 26,
                VerticalAlignment = VerticalAlignment.Center
            });
            headerStack.Children.Add(new TextBlock
            {
                Text = "Chào bạn! Tôi là Trợ lý Catstume AI.",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(headerStack);

            // Mô tả năng lực trợ lý AI tương ứng với vai trò và phạm vi quyền hạn theo Ma trận phân quyền
            string roleDescription = role switch
            {
                "Admin" or "Manager" => "Tôi có thể hỗ trợ bạn theo dõi doanh thu & KPI toàn hệ thống, kiểm tra hàng tồn kho thấp, tra cứu đơn hàng và gợi ý đề xuất tạo đơn nhanh.",
                "Sales" => "Tôi có thể hỗ trợ bạn tra cứu doanh số cá nhân, top sản phẩm bán chạy, kiểm tra đơn hàng do bạn lập, kiểm tra tồn kho và tìm kiếm mẫu trang phục cho khách.",
                "Warehouse" => "Tôi có thể hỗ trợ bạn kiểm tra các mặt hàng sắp hết tồn kho (Low Stock), tra cứu tồn kho từng biến thể sản phẩm và kiểm tra danh sách đơn hàng cần xuất kho.",
                _ => "Vui lòng đăng nhập bằng tài khoản nhân viên hoặc quản trị để sử dụng Trợ lý Catstume AI."
            };

            var descText = new TextBlock
            {
                Text = roleDescription,
                FontSize = 12,
                Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18
            };
            stack.Children.Add(descText);

            var promptTitle = new TextBlock
            {
                Text = $"Gợi ý câu hỏi nhanh ({GetRoleDisplayName(role ?? "Khách")}):",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["TextMutedBrush"],
                Margin = new Thickness(0, 4, 0, 0)
            };
            stack.Children.Add(promptTitle);

            // Gợi ý danh sách câu hỏi phù hợp tuyệt đối với ma trận phân quyền
            var promptDefs = GetRoleBasedPrompts(role);

            var promptWrap = new StackPanel { Spacing = 6 };
            foreach (var prompt in promptDefs)
            {
                var btn = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Background = (Brush)Application.Current.Resources["SecondarySoftBrush"],
                    BorderBrush = (Brush)Application.Current.Resources["BorderSubtleBrush"],
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(10, 5, 12, 5)
                };

                var btnContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
                btnContent.Children.Add(new Image
                {
                    Source = new SvgImageSource(new Uri($"ms-appx:///Assets/Icons/{prompt.IconSvg}")),
                    Width = 16,
                    Height = 16,
                    VerticalAlignment = VerticalAlignment.Center
                });
                btnContent.Children.Add(new TextBlock
                {
                    Text = prompt.Title,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)Application.Current.Resources["SecondaryDarkBrush"],
                    VerticalAlignment = VerticalAlignment.Center
                });
                btn.Content = btnContent;

                string queryText = prompt.Query;
                btn.Click += async (_, _) =>
                {
                    AiChatInputBox.Text = queryText;
                    await SendAiMessageAsync();
                };
                promptWrap.Children.Add(btn);
            }
            stack.Children.Add(promptWrap);

            welcomeCard.Child = stack;
            AiChatMessagesPanel.Children.Add(welcomeCard);
        }

        /// <summary>
        /// Danh mục câu hỏi gợi ý AI tuân thủ nghiêm ngặt Ma trận phân quyền 4 vai trò.
        /// </summary>
        private static (string IconSvg, string Title, string Query)[] GetRoleBasedPrompts(string? role)
        {
            return role switch
            {
                // 1. Admin & Manager: Toàn quyền báo cáo hệ thống, KPI, cảnh báo kho thấp, xem tất cả đơn
                "Admin" or "Manager" => new (string IconSvg, string Title, string Query)[]
                {
                    ("ai_chart_revenue.svg", "Báo cáo doanh thu & KPI", "Báo cáo doanh thu và KPI tổng quan"),
                    ("ai_hot_flame.svg", "Top sản phẩm bán chạy", "Xem top sản phẩm bán chạy nhất"),
                    ("ai_box_warning.svg", "Kiểm tra hàng tồn kho thấp", "Kiểm tra các mặt hàng sắp hết tồn kho"),
                    ("ai_tool_wrench.svg", "Xem danh sách đơn hàng", "Cho tôi xem danh sách đơn hàng mới nhất"),
                    ("tshirt.svg", "Tìm kiếm sản phẩm", "Shop có áo thun màu đen không?")
                },

                // 2. Sales: Chỉ xem doanh số cá nhân (my_sales), top bán chạy, đơn do mình lập, tồn kho, tìm kiếm trang phục
                // Tuyệt đối KHÔNG gợi ý hàng sắp hết tồn kho (get_low_stock) hoặc KPI toàn hệ thống
                "Sales" => new (string IconSvg, string Title, string Query)[]
                {
                    ("ai_user_sales.svg", "Doanh số cá nhân của tôi", "Xem doanh số cá nhân của tôi"),
                    ("ai_hot_flame.svg", "Top sản phẩm bán chạy", "Xem top sản phẩm bán chạy nhất"),
                    ("ai_tool_wrench.svg", "Đơn hàng do tôi lập", "Liệt kê các đơn hàng của tôi"),
                    ("box_order.svg", "Kiểm tra tồn kho sản phẩm", "Kiểm tra tồn kho áo thun"),
                    ("tshirt.svg", "Tìm mẫu áo cho khách", "Shop có áo thun màu đen không?")
                },

                // 3. Warehouse: Cảnh báo hàng tồn kho thấp (low-stock), tra cứu tồn kho, đơn hàng cần xuất kho
                // Tuyệt đối KHÔNG gợi ý doanh thu, doanh số cá nhân, khách hàng hoặc tạo đơn
                "Warehouse" => new (string IconSvg, string Title, string Query)[]
                {
                    ("ai_box_warning.svg", "Cảnh báo hàng sắp hết kho", "Kiểm tra các mặt hàng sắp hết tồn kho"),
                    ("box_order.svg", "Tra cứu tồn kho chi tiết", "Tra cứu tồn kho các biến thể sản phẩm"),
                    ("ai_tool_wrench.svg", "Kiểm tra đơn hàng cần xuất", "Kiểm tra danh sách đơn hàng cần xuất kho"),
                    ("tshirt.svg", "Tra cứu thông tin hàng hóa", "Kiểm tra danh sách các loại áo thun")
                },

                // 4. Chưa đăng nhập
                _ => Array.Empty<(string IconSvg, string Title, string Query)>()
            };
        }

        private async Task SendAiMessageAsync()
        {
            string message = AiChatInputBox.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(message)) return;

            AiChatInputBox.Text = string.Empty;
            AiChatInputBox.IsEnabled = false;
            AiChatSendBtn.IsEnabled = false;
            AiChatLoadingRing.Visibility = Visibility.Visible;
            AiChatLoadingRing.IsActive = true;

            // 1. Thêm tin nhắn của User
            AppendUserMessageBubble(message);
            ScrollChatToBottom();

            // 2. Thêm bubble loading tạm thời
            var loadingBubble = AppendLoadingBubble();
            ScrollChatToBottom();

            try
            {
                var response = await AiClientService.Instance.SendMessageAsync(message);

                // Gỡ bubble loading
                AiChatMessagesPanel.Children.Remove(loadingBubble);

                if (response != null)
                {
                    AppendAssistantMessageBubble(response);

                    if (response.HasDeniedTools)
                    {
                        AiDeniedNoticeBar.IsOpen = true;
                        AiDeniedNoticeBar.Message = "Có yêu cầu bị từ chối do tài khoản hiện tại không đủ quyền hạn theo quy định RBAC.";
                    }
                    else
                    {
                        AiDeniedNoticeBar.IsOpen = false;
                    }
                }
                else
                {
                    AppendErrorBubble("Không nhận được phản hồi từ máy chủ AI. Vui lòng thử lại.");
                }
            }
            catch (ApiException apiEx)
            {
                AiChatMessagesPanel.Children.Remove(loadingBubble);
                string detail = apiEx.Detail ?? apiEx.Message;
                if (apiEx.StatusCode == 401)
                {
                    detail = "Phiên làm việc đã hết hạn. Vui lòng đăng nhập lại để tiếp tục sử dụng Trợ lý AI.";
                }
                else if (apiEx.StatusCode == 503)
                {
                    detail = "Dịch vụ AI chưa khả dụng hoặc chưa cấu hình LLM_API_KEY trên máy chủ Web API.";
                }
                AppendErrorBubble($"Lỗi ({apiEx.StatusCode}): {detail}");
            }
            catch (Exception ex)
            {
                AiChatMessagesPanel.Children.Remove(loadingBubble);
                AppendErrorBubble($"Lỗi kết nối: {ex.Message}");
            }
            finally
            {
                AiChatInputBox.IsEnabled = true;
                AiChatSendBtn.IsEnabled = true;
                AiChatLoadingRing.Visibility = Visibility.Collapsed;
                AiChatLoadingRing.IsActive = false;
                AiChatInputBox.Focus(FocusState.Programmatic);
                ScrollChatToBottom();
            }
        }

        private void AppendUserMessageBubble(string text)
        {
            var bubble = new Border
            {
                Background = (Brush)Application.Current.Resources["PrimaryGradientBrush"],
                BorderBrush = (Brush)Application.Current.Resources["Primary3DLipBrush"],
                BorderThickness = new Thickness(1, 1, 1, 2),
                CornerRadius = new CornerRadius(16, 16, 4, 16),
                Padding = new Thickness(12, 10, 12, 10),
                HorizontalAlignment = HorizontalAlignment.Right,
                MaxWidth = 340
            };

            bubble.Child = new TextBlock
            {
                Text = text,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                TextWrapping = TextWrapping.Wrap
            };

            AiChatMessagesPanel.Children.Add(bubble);
        }

        private Border AppendLoadingBubble()
        {
            var loadingBorder = new Border
            {
                Background = (Brush)Application.Current.Resources["GlassSidebarBrush"],
                BorderBrush = (Brush)Application.Current.Resources["Glass3DBorderBrush"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16, 16, 16, 4),
                Padding = new Thickness(12, 8, 12, 8),
                HorizontalAlignment = HorizontalAlignment.Left,
                MaxWidth = 320
            };

            var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new Image
            {
                Source = new SvgImageSource(new Uri("ms-appx:///Assets/Icons/lucky_cat_mascot.svg")),
                Width = 20,
                Height = 20,
                VerticalAlignment = VerticalAlignment.Center
            });
            var ring = new ProgressRing
            {
                Width = 14,
                Height = 14,
                IsActive = true,
                Foreground = (Brush)Application.Current.Resources["PrimaryBrush"]
            };
            stack.Children.Add(ring);
            stack.Children.Add(new TextBlock
            {
                Text = "Catstume AI đang suy nghĩ...",
                FontSize = 11.5,
                Foreground = (Brush)Application.Current.Resources["TextMutedBrush"],
                VerticalAlignment = VerticalAlignment.Center
            });

            loadingBorder.Child = stack;
            AiChatMessagesPanel.Children.Add(loadingBorder);
            return loadingBorder;
        }

        private void AppendAssistantMessageBubble(AiChatResponse response)
        {
            var container = new Border
            {
                Background = (Brush)Application.Current.Resources["GlassCardBrush"],
                BorderBrush = (Brush)Application.Current.Resources["Glass3DBorderBrush"],
                BorderThickness = new Thickness(1, 1, 1, 2),
                CornerRadius = new CornerRadius(16, 16, 16, 4),
                Padding = new Thickness(14, 12, 14, 12),
                HorizontalAlignment = HorizontalAlignment.Left,
                MaxWidth = 380
            };

            var stack = new StackPanel { Spacing = 8 };

            // Header Mascot avatar + name
            var botHeader = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            botHeader.Children.Add(new Image
            {
                Source = new SvgImageSource(new Uri("ms-appx:///Assets/Icons/lucky_cat_mascot.svg")),
                Width = 20,
                Height = 20,
                VerticalAlignment = VerticalAlignment.Center
            });
            botHeader.Children.Add(new TextBlock
            {
                Text = "Trợ lý Catstume",
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)Application.Current.Resources["PrimaryDarkBrush"],
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(botHeader);

            // 1. Phản hồi văn bản từ AI (render inline Markdown: **bold**, *italic*, `code`)
            if (!string.IsNullOrWhiteSpace(response.Reply))
            {
                stack.Children.Add(BuildMarkdownTextBlock(response.Reply));
            }

            // 2. Hiển thị các tool đã gọi (ToolCalls) kèm trạng thái quyền
            if (response.ToolCalls != null && response.ToolCalls.Count > 0)
            {
                var toolsPanel = new StackPanel { Spacing = 6, Margin = new Thickness(0, 4, 0, 0) };

                foreach (var tool in response.ToolCalls)
                {
                    bool isDenied = string.Equals(tool.Status, "denied", StringComparison.OrdinalIgnoreCase);

                    var toolCard = new Border
                    {
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(10, 6, 10, 6),
                        Background = isDenied
                            ? new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(30, 255, 75, 75))
                            : (Brush)Application.Current.Resources["SecondarySoftBrush"],
                        BorderBrush = isDenied
                            ? new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(120, 255, 75, 75))
                            : (Brush)Application.Current.Resources["BorderSubtleBrush"],
                        BorderThickness = new Thickness(1)
                    };

                    var toolStack = new StackPanel { Spacing = 3 };

                    var toolHeader = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                    string iconSvg = isDenied ? "ai_shield_lock.svg" : "ai_tool_wrench.svg";
                    toolHeader.Children.Add(new Image
                    {
                        Source = new SvgImageSource(new Uri($"ms-appx:///Assets/Icons/{iconSvg}")),
                        Width = 14,
                        Height = 14,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    toolHeader.Children.Add(new TextBlock
                    {
                        Text = $"Công cụ: {tool.ToolName}",
                        FontSize = 11,
                        FontWeight = FontWeights.Bold,
                        Foreground = isDenied ? (Brush)Application.Current.Resources["PrimaryDarkBrush"] : (Brush)Application.Current.Resources["SecondaryDarkBrush"],
                        VerticalAlignment = VerticalAlignment.Center
                    });

                    if (isDenied)
                    {
                        var badge = new Border
                        {
                            Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(220, 239, 68, 68)),
                            CornerRadius = new CornerRadius(4),
                            Padding = new Thickness(4, 1, 4, 1)
                        };
                        badge.Child = new TextBlock
                        {
                            Text = "BỊ TỪ CHỐI",
                            FontSize = 9.5,
                            FontWeight = FontWeights.Bold,
                            Foreground = new SolidColorBrush(Microsoft.UI.Colors.White)
                        };
                        toolHeader.Children.Add(badge);
                    }
                    toolStack.Children.Add(toolHeader);

                    string detail = isDenied ? (tool.DenyReason ?? tool.Summary ?? "Không đủ quyền.") : (tool.Summary ?? "Đã thực thi thành công.");
                    var toolDesc = new TextBlock
                    {
                        Text = detail,
                        FontSize = 11,
                        Foreground = isDenied ? new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 185, 28, 28)) : (Brush)Application.Current.Resources["TextSecondaryBrush"],
                        TextWrapping = TextWrapping.Wrap
                    };
                    toolStack.Children.Add(toolDesc);

                    toolCard.Child = toolStack;
                    toolsPanel.Children.Add(toolCard);
                }

                stack.Children.Add(toolsPanel);
            }

            // 3. Đề xuất tạo đơn hàng (PendingAction) kèm nút Xác nhận
            if (response.PendingAction != null)
            {
                var action = response.PendingAction;
                var actionCard = new Border
                {
                    Background = (Brush)Application.Current.Resources["PrimaryPaleBrush"],
                    BorderBrush = (Brush)Application.Current.Resources["PrimaryDarkBrush"],
                    BorderThickness = new Thickness(1.2),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(0, 6, 0, 0)
                };

                var actionStack = new StackPanel { Spacing = 6 };
                var actionTitleStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                actionTitleStack.Children.Add(new Image
                {
                    Source = new SvgImageSource(new Uri("ms-appx:///Assets/Icons/box_order.svg")),
                    Width = 16,
                    Height = 16,
                    VerticalAlignment = VerticalAlignment.Center
                });
                actionTitleStack.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(action.Title) ? "Đề xuất tạo đơn hàng" : action.Title,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = (Brush)Application.Current.Resources["PrimaryDarkBrush"]
                });
                actionStack.Children.Add(actionTitleStack);

                if (!string.IsNullOrWhiteSpace(action.Summary))
                {
                    actionStack.Children.Add(new TextBlock
                    {
                        Text = action.Summary,
                        FontSize = 11.5,
                        Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
                        TextWrapping = TextWrapping.Wrap
                    });
                }

                var btnGroup = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
                var confirmBtn = new Button
                {
                    Content = "Xác nhận tạo đơn",
                    Style = (Style)Application.Current.Resources["PrimaryButtonStyle"],
                    Height = 32,
                    Padding = new Thickness(14, 0, 14, 0),
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold
                };
                var cancelBtn = new Button
                {
                    Content = "Hủy bỏ",
                    Height = 32,
                    Padding = new Thickness(12, 0, 12, 0),
                    FontSize = 11.5,
                    Background = (Brush)Application.Current.Resources["SecondarySoftBrush"],
                    Foreground = (Brush)Application.Current.Resources["SecondaryDarkBrush"],
                    BorderThickness = new Thickness(0)
                };

                confirmBtn.Click += async (_, _) =>
                {
                    confirmBtn.IsEnabled = false;
                    cancelBtn.IsEnabled = false;
                    await ExecuteAiPendingActionAsync(action, actionCard);
                };

                cancelBtn.Click += (_, _) =>
                {
                    actionCard.Visibility = Visibility.Collapsed;
                    ShowSuccessNotification("Đã hủy", "Đã hủy bỏ đề xuất tạo đơn từ Trợ lý AI.");
                };

                btnGroup.Children.Add(confirmBtn);
                btnGroup.Children.Add(cancelBtn);
                actionStack.Children.Add(btnGroup);

                actionCard.Child = actionStack;
                stack.Children.Add(actionCard);
            }

            container.Child = stack;
            AiChatMessagesPanel.Children.Add(container);
        }

        private Task ExecuteAiPendingActionAsync(AiPendingActionDto action, Border actionCard)
        {
            try
            {
                // Kiểm tra quyền: Sales, Admin, Manager mới được tạo đơn; Warehouse không có quyền
                var role = AuthService.Instance.CurrentUser?.Role;
                if (role == catstume.Core.Enums.RoleNames.Warehouse)
                {
                    ShowErrorNotification("Từ chối quyền", "Vai trò Thủ kho (Warehouse) không có quyền tạo đơn hàng.");
                    return Task.CompletedTask;
                }

                actionCard.Visibility = Visibility.Collapsed;
                ShowSuccessNotification("Đã duyệt đề xuất", $"Đã xác nhận: {action.Title}. Đang điều hướng đến trang Đơn hàng.");
                NavigateToTag("Orders");
            }
            catch (Exception ex)
            {
                ShowErrorNotification("Lỗi tạo đơn", ex.Message);
            }
            return Task.CompletedTask;
        }

        private void AppendErrorBubble(string errorMessage)
        {
            var errBorder = new Border
            {
                Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(30, 239, 68, 68)),
                BorderBrush = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(120, 239, 68, 68)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(12, 8, 12, 8),
                HorizontalAlignment = HorizontalAlignment.Left,
                MaxWidth = 360
            };

            var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new Image
            {
                Source = new SvgImageSource(new Uri("ms-appx:///Assets/Icons/ai_alert_warning.svg")),
                Width = 16,
                Height = 16,
                VerticalAlignment = VerticalAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = errorMessage,
                FontSize = 11.5,
                Foreground = (Brush)Application.Current.Resources["PrimaryDarkBrush"],
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            });

            errBorder.Child = stack;
            AiChatMessagesPanel.Children.Add(errBorder);
        }

        private static TextBlock BuildMarkdownTextBlock(string text)
        {
            var tb = new TextBlock
            {
                FontSize = 12.5,
                Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18
            };

            var regex = new System.Text.RegularExpressions.Regex(@"(\*\*[^*]+\*\*|\*[^*\n]+\*|`[^`\n]+`)");
            int lastIndex = 0;

            foreach (System.Text.RegularExpressions.Match match in regex.Matches(text))
            {
                if (match.Index > lastIndex)
                {
                    tb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                    {
                        Text = text.Substring(lastIndex, match.Index - lastIndex)
                    });
                }

                string token = match.Value;
                if (token.StartsWith("**") && token.EndsWith("**") && token.Length > 4)
                {
                    tb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                    {
                        Text = token.Substring(2, token.Length - 4),
                        FontWeight = FontWeights.Bold
                    });
                }
                else if (token.StartsWith("*") && token.EndsWith("*") && token.Length > 2)
                {
                    tb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                    {
                        Text = token.Substring(1, token.Length - 2),
                        FontStyle = Windows.UI.Text.FontStyle.Italic
                    });
                }
                else if (token.StartsWith("`") && token.EndsWith("`") && token.Length > 2)
                {
                    tb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                    {
                        Text = token.Substring(1, token.Length - 2),
                        FontFamily = new FontFamily("Consolas"),
                        Foreground = (Brush)Application.Current.Resources["PrimaryDarkBrush"]
                    });
                }

                lastIndex = match.Index + match.Length;
            }

            if (lastIndex < text.Length)
            {
                tb.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                {
                    Text = text.Substring(lastIndex)
                });
            }

            return tb;
        }

        private void ScrollChatToBottom()
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                AiChatScrollViewer.ChangeView(null, AiChatScrollViewer.ScrollableHeight + 500, null, true);
            });
        }

        #endregion
    }
}
