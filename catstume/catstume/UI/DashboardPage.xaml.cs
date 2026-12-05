using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using catstume.Products;
using catstume.Reports;
using catstume.Core.DTOs.Reports;
using catstume.Core.Enums;
using catstume.Services;
using catstume.Shared;

namespace catstume.UI
{
    public sealed partial class DashboardPage : Page
    {
        private readonly ReportApiService _reportRepo = new();
        private readonly ProductService _productService = new();

        public DashboardPage()
        {
            InitializeComponent();
            Loaded += DashboardPage_Loaded;
        }

        private async void DashboardPage_Loaded(object sender, RoutedEventArgs e)
        {
            if (RefreshDashboardBtn != null)
                ProductCardFactory.AttachTactilePress(RefreshDashboardBtn, 1.8, 6f);
            if (QuickCreateOrderBtn != null)
                ProductCardFactory.AttachTactilePress(QuickCreateOrderBtn, 2.2, 6f);
            if (ViewReportsDetailBtn != null)
                ProductCardFactory.AttachTactilePress(ViewReportsDetailBtn, 1.8, 6f);

            await LoadAllDashboardDataAsync();
        }

        private async void RefreshDashboardBtn_Click(object sender, RoutedEventArgs e)
        {
            await LoadAllDashboardDataAsync();
        }

        private void QuickCreateOrderBtn_Click(object sender, RoutedEventArgs e)
        {
            MainWindow.Current?.NavigateToTag("CreateOrder");
        }

        private void ViewReportsDetailBtn_Click(object sender, RoutedEventArgs e)
        {
            MainWindow.Current?.NavigateToTag("Reports");
        }

        private void GoToInventoryBtn_Click(object sender, RoutedEventArgs e)
        {
            MainWindow.Current?.NavigateToTag("Inventory");
        }

        private void KpiOrdersCard_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            MainWindow.Current?.NavigateToTag("Orders");
        }

        private void KpiCustomersCard_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            MainWindow.Current?.NavigateToTag("Customers");
        }

        private void KpiLowStockCard_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            MainWindow.Current?.NavigateToTag("Inventory");
        }

        private async Task LoadAllDashboardDataAsync()
        {
            if (LoadingRing != null)
            {
                LoadingRing.Visibility = Visibility.Visible;
                LoadingRing.IsActive = true;
            }

            try
            {
                string? role = AuthService.Instance.CurrentRole;
                if (string.Equals(role, RoleNames.Admin, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(role, RoleNames.Manager, StringComparison.OrdinalIgnoreCase))
                {
                    await Task.WhenAll(
                        LoadKpiAsync(),
                        LoadRevenueChartAsync(),
                        LoadTopProductsAsync(),
                        LoadLowStockAsync()
                    );
                }
                else if (string.Equals(role, RoleNames.Sales, StringComparison.OrdinalIgnoreCase))
                {
                    await LoadSalesDashboardAsync();
                }
                else if (string.Equals(role, RoleNames.Warehouse, StringComparison.OrdinalIgnoreCase))
                {
                    await LoadWarehouseDashboardAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Dashboard] Error loading data: {ex.Message}");
            }
            finally
            {
                if (LoadingRing != null)
                {
                    LoadingRing.IsActive = false;
                    LoadingRing.Visibility = Visibility.Collapsed;
                }
            }
        }

        private async Task LoadSalesDashboardAsync()
        {
            RevenueChartContainer.Children.Clear();
            TopProductsContainer.Children.Clear();
            LowStockContainer.Children.Clear();

            KpiCustomersText.Text = "—";
            KpiLowStockText.Text = "—";
            LowStockBadgeText.Text = "Giới hạn quyền";
            RenderEmptyNotice(RevenueChartContainer, "Doanh thu toàn hệ thống chỉ hiển thị với Admin / Manager.");
            RenderEmptyNotice(TopProductsContainer, "Top sản phẩm toàn hệ thống chỉ hiển thị với Admin / Manager.");
            RenderEmptyNotice(LowStockContainer, "Cảnh báo tồn kho chỉ hiển thị với Admin / Manager / Warehouse.");

            try
            {
                var mySales = await _reportRepo.GetMySalesAsync();
                if (mySales != null)
                {
                    KpiRevenueText.Text = mySales.CompletedRevenueFormatted;
                    KpiRevenueSubText.Text = $"Doanh số cá nhân (Tạm tính: {mySales.TotalRevenueFormatted})";
                    KpiOrdersText.Text = $"{mySales.TotalOrders:N0} đơn";
                    KpiOrdersSubText.Text = $"{mySales.CompletedOrders:N0} hoàn thành • {mySales.ProcessingOrders:N0} xử lý";
                }
            }
            catch
            {
                KpiRevenueText.Text = "0 đ";
                KpiOrdersText.Text = "0 đơn";
            }
        }

        private async Task LoadWarehouseDashboardAsync()
        {
            RevenueChartContainer.Children.Clear();
            TopProductsContainer.Children.Clear();

            KpiRevenueText.Text = "—";
            KpiRevenueSubText.Text = "Không thuộc quyền Kho";
            KpiOrdersText.Text = "—";
            KpiOrdersSubText.Text = "Xem danh sách tại mục Đơn hàng";
            KpiCustomersText.Text = "—";
            KpiLowStockText.Text = "Đang tải...";

            RenderEmptyNotice(RevenueChartContainer, "Doanh thu tài chính chỉ hiển thị với Admin / Manager.");
            RenderEmptyNotice(TopProductsContainer, "Thống kê bán chạy chỉ hiển thị với Admin / Manager.");

            await LoadLowStockAsync();
            KpiLowStockText.Text = LowStockContainer.Children.Count > 0 ? "Xem bên dưới" : "0 biến thể";
        }

        private async Task LoadKpiAsync()
        {
            try
            {
                var kpi = await _reportRepo.GetSummaryKpiAsync();
                if (kpi != null)
                {
                    KpiRevenueText.Text = kpi.CompletedRevenueFormatted;
                    KpiRevenueSubText.Text = $"Tạm tính: {kpi.TotalRevenueFormatted}";

                    KpiOrdersText.Text = $"{kpi.TotalOrders:N0} đơn";
                    KpiOrdersSubText.Text = $"{kpi.CompletedOrders:N0} hoàn thành • {kpi.ProcessingOrders:N0} xử lý";

                    KpiCustomersText.Text = $"{kpi.TotalCustomers:N0} khách";
                    KpiLowStockText.Text = $"{kpi.LowStockCount:N0} biến thể";
                }
            }
            catch (Exception ex)
            {
                KpiRevenueText.Text = "0 đ";
                KpiOrdersText.Text = "0 đơn";
                KpiCustomersText.Text = "0 khách";
                KpiLowStockText.Text = "0";
                System.Diagnostics.Debug.WriteLine($"[Dashboard] KPI Error: {ex.Message}");
            }
        }

        private async Task LoadRevenueChartAsync()
        {
            RevenueChartContainer.Children.Clear();
            try
            {
                var dailyList = await _reportRepo.GetRevenueByDayAsync(7);
                if (dailyList.Count == 0)
                {
                    RenderEmptyNotice(RevenueChartContainer, "Chưa có dữ liệu doanh thu gần đây.");
                    return;
                }

                decimal maxRev = dailyList.Max(d => d.Revenue);
                if (maxRev <= 0) maxRev = 1;

                foreach (var item in dailyList)
                {
                    var row = CreateRevenueRow(item.DateString, item.RevenueFormatted, $"{item.OrderCount} đơn", item.Revenue, maxRev);
                    RevenueChartContainer.Children.Add(row);
                }
            }
            catch (Exception ex)
            {
                RenderEmptyNotice(RevenueChartContainer, "Lỗi nạp doanh thu: " + ex.Message);
            }
        }

        private UIElement CreateRevenueRow(string label, string revenueText, string subText, decimal val, decimal maxVal)
        {
            var border = new Border
            {
                Background = ProductCardFactory.BrushFromHex("#F8FAFC"),
                BorderBrush = ProductCardFactory.BrushFromHex("#E2E8F0"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10)
            };

            var stack = new StackPanel { Spacing = 6 };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            leftStack.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = ProductCardFactory.BrushFromHex("#1E293B")
            });
            leftStack.Children.Add(new TextBlock
            {
                Text = subText,
                FontSize = 11.5,
                Foreground = ProductCardFactory.BrushFromHex("#64748B"),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(leftStack, 0);
            grid.Children.Add(leftStack);

            var revText = new TextBlock
            {
                Text = revenueText,
                FontSize = 13.5,
                FontWeight = FontWeights.ExtraBold,
                Foreground = ProductCardFactory.BrushFromHex("#E11D48"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(revText, 1);
            grid.Children.Add(revText);

            stack.Children.Add(grid);

            // Progress bar
            double percent = (double)(val / maxVal);
            if (percent > 1.0) percent = 1.0;
            if (percent < 0.04 && val > 0) percent = 0.04;

            var progressBg = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = ProductCardFactory.BrushFromHex("#E2E8F0"),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            var progressFill = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = ProductCardFactory.BrushFromHex("#FB7185"),
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = Math.Max(12, percent * 460)
            };

            var progGrid = new Grid();
            progGrid.Children.Add(progressBg);
            progGrid.Children.Add(progressFill);
            stack.Children.Add(progGrid);

            border.Child = stack;
            return border;
        }

        private async Task LoadTopProductsAsync()
        {
            TopProductsContainer.Children.Clear();
            try
            {
                var topList = await _reportRepo.GetTopSellingProductsAsync(4);
                if (topList.Count == 0)
                {
                    RenderEmptyNotice(TopProductsContainer, "Chưa có sản phẩm nào được bán ra.");
                    return;
                }

                foreach (var item in topList)
                {
                    var card = new Border
                    {
                        Background = ProductCardFactory.BrushFromHex("#F8FAFC"),
                        BorderBrush = ProductCardFactory.BrushFromHex("#E2E8F0"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(12, 9, 12, 9)
                    };

                    var grid = new Grid { ColumnSpacing = 10 };
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    string badgeBg = item.Rank switch
                    {
                        1 => "#FEF3C7",
                        2 => "#E2E8F0",
                        3 => "#FFEDD5",
                        _ => "#F1F5F9"
                    };
                    string badgeFg = item.Rank switch
                    {
                        1 => "#B45309",
                        2 => "#475569",
                        3 => "#C2410C",
                        _ => "#64748B"
                    };

                    var rankBadge = new Border
                    {
                        Width = 26,
                        Height = 26,
                        CornerRadius = new CornerRadius(7),
                        Background = ProductCardFactory.BrushFromHex(badgeBg),
                        Child = new TextBlock
                        {
                            Text = $"#{item.Rank}",
                            FontSize = 11,
                            FontWeight = FontWeights.ExtraBold,
                            Foreground = ProductCardFactory.BrushFromHex(badgeFg),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    Grid.SetColumn(rankBadge, 0);
                    grid.Children.Add(rankBadge);

                    var nameStack = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
                    nameStack.Children.Add(new TextBlock
                    {
                        Text = item.ProductName,
                        FontSize = 13,
                        FontWeight = FontWeights.Bold,
                        Foreground = ProductCardFactory.BrushFromHex("#0F172A"),
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxLines = 1
                    });
                    nameStack.Children.Add(new TextBlock
                    {
                        Text = item.CategoryName,
                        FontSize = 11,
                        Foreground = ProductCardFactory.BrushFromHex("#64748B")
                    });
                    Grid.SetColumn(nameStack, 1);
                    grid.Children.Add(nameStack);

                    var statStack = new StackPanel { Spacing = 1, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                    statStack.Children.Add(new TextBlock
                    {
                        Text = $"{item.TotalQuantity} đã bán",
                        FontSize = 12.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = ProductCardFactory.BrushFromHex("#0284C7"),
                        HorizontalAlignment = HorizontalAlignment.Right
                    });
                    statStack.Children.Add(new TextBlock
                    {
                        Text = item.RevenueFormatted,
                        FontSize = 11,
                        Foreground = ProductCardFactory.BrushFromHex("#64748B"),
                        HorizontalAlignment = HorizontalAlignment.Right
                    });
                    Grid.SetColumn(statStack, 2);
                    grid.Children.Add(statStack);

                    card.Child = grid;
                    TopProductsContainer.Children.Add(card);
                }
            }
            catch (Exception ex)
            {
                RenderEmptyNotice(TopProductsContainer, "Lỗi nạp top sản phẩm: " + ex.Message);
            }
        }

        private async Task LoadLowStockAsync()
        {
            LowStockContainer.Children.Clear();
            try
            {
                var items = await Task.Run(() => _productService.GetLowStockItems(5));
                LowStockBadgeText.Text = $"Kiểm kho ({items.Count}) →";

                if (items.Count == 0)
                {
                    RenderEmptyNotice(LowStockContainer, "Tồn kho an toàn, không có mặt hàng sắp hết.");
                    return;
                }

                foreach (var item in items.Take(4))
                {
                    var card = new Border
                    {
                        Background = ProductCardFactory.BrushFromHex("#F8FAFC"),
                        BorderBrush = ProductCardFactory.BrushFromHex("#E2E8F0"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(12, 8, 12, 8)
                    };

                    var grid = new Grid { ColumnSpacing = 10 };
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var infoStack = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
                    infoStack.Children.Add(new TextBlock
                    {
                        Text = item.ProductName,
                        FontSize = 13,
                        FontWeight = FontWeights.Bold,
                        Foreground = ProductCardFactory.BrushFromHex("#0F172A"),
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxLines = 1
                    });
                    infoStack.Children.Add(new TextBlock
                    {
                        Text = $"{item.Size} / {item.Color} • SKU: {item.Sku}",
                        FontSize = 11,
                        Foreground = ProductCardFactory.BrushFromHex("#64748B")
                    });
                    Grid.SetColumn(infoStack, 0);
                    grid.Children.Add(infoStack);

                    string badgeBg = item.StockQuantity <= 2 ? "#FEE2E2" : "#FEF3C7";
                    string badgeFg = item.StockQuantity <= 2 ? "#DC2626" : "#D97706";

                    var stockBadge = new Border
                    {
                        Background = ProductCardFactory.BrushFromHex(badgeBg),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(8, 3, 8, 3),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = $"Còn {item.StockQuantity}",
                            FontSize = 11.5,
                            FontWeight = FontWeights.ExtraBold,
                            Foreground = ProductCardFactory.BrushFromHex(badgeFg)
                        }
                    };
                    Grid.SetColumn(stockBadge, 1);
                    grid.Children.Add(stockBadge);

                    card.Child = grid;
                    LowStockContainer.Children.Add(card);
                }
            }
            catch (Exception ex)
            {
                RenderEmptyNotice(LowStockContainer, "Lỗi nạp tồn kho: " + ex.Message);
            }
        }

        private static void RenderEmptyNotice(Panel container, string message)
        {
            var text = new TextBlock
            {
                Text = message,
                FontSize = 12,
                Foreground = ProductCardFactory.BrushFromHex("#94A3B8"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 8)
            };
            container.Children.Add(text);
        }
    }
}
