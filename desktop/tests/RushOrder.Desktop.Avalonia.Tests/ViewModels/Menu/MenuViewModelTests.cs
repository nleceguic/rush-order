using System.Net;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Menu;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Avalonia.Views.Menu;
using RushOrder.Desktop.Core.Menu;
using Xunit;
using static RushOrder.Desktop.Avalonia.Tests.Support.MenuHarness;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Menu;

public class MenuViewModelTests
{
    // The smallest PNG there is: one pixel.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private static string[] Shown(MenuViewModel menu) => [.. menu.Products.Select(p => p.Name)];

    private static string[] Names(JsonElement array) => [.. array.EnumerateArray().Select(e => e.GetString()!)];

    private static ProductRowViewModel Row(MenuViewModel menu, string name) => menu.Products.Single(p => p.Name == name);

    private static async Task OpenAsync(MenuViewModel menu, string name)
    {
        menu.EditProductCommand.Execute(Row(menu, name));
        await Eventually.UntilAsync(() => menu.Editor.State == WidgetLoadState.Ready);
    }

    // ── The list ─────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task It_opens_on_the_first_category()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();

        Assert.Equal([("Entrantes", 2), ("Postres", 1)], menu.Categories.Select(c => (c.Name, c.Count)));
        Assert.Equal("Entrantes", menu.SelectedCategory!.Name);
        Assert.Equal(["Croquetas", "Gazpacho"], Shown(menu));
        Assert.Equal("3 platos · 1 agotado", menu.Summary);
        Assert.Equal(["Popular"], menu.Products[0].Tags);
        Assert.Equal(["12", ""], menu.Products.Select(p => p.StockText));
    }

    [AvaloniaFact]
    public async Task Searching_and_sold_out_look_in_the_whole_menu()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();

        menu.Query = "FLÁN";
        Assert.Equal(["Flan"], Shown(menu));
        Assert.Null(menu.SelectedCategory);
        Assert.True(menu.Products[0].ShowsCategory);

        menu.Query = "";
        menu.OnlySoldOut = true;
        Assert.Equal(["Flan"], Shown(menu));
        menu.Query = "croq";
        Assert.Equal("Ningún plato coincide.", menu.EmptyText);

        menu.SelectedCategory = menu.Categories[0];
        Assert.Equal(("", false), (menu.Query, menu.OnlySoldOut));
        Assert.Equal(["Croquetas", "Gazpacho"], Shown(menu));
    }

    [AvaloniaFact]
    public async Task A_menu_that_cannot_load_says_so_and_offers_a_retry()
    {
        using var app = new MenuHarness();
        app.Api.Unreachable = true;
        var menu = await app.MenuAsync();
        Assert.Equal(WidgetLoadState.Offline, menu.State);

        app.Api.Unreachable = false;
        await menu.RetryCommand.ExecuteAsync(null);
        Assert.Equal(WidgetLoadState.Ready, menu.State);
    }

    [AvaloniaFact]
    public async Task A_change_made_elsewhere_shows_up()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();

        app.Products[1] = Product(Gazpacho, Starters, "Gazpacho", 6m, available: false);
        await menu.OnMenuChanged("r");
        await Eventually.UntilAsync(() => !Row(menu, "Gazpacho").IsAvailable);

        Assert.Equal(OrderFormat.Money(6m), Row(menu, "Gazpacho").PriceText);
        Assert.Empty(app.Sent);
    }

    [AvaloniaFact]
    public async Task Coming_from_a_dish_on_another_screen_opens_it()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();

        menu.OnNavigatedTo(Flan);
        await Eventually.UntilAsync(() => menu.Editor.IsOpen);

        Assert.Equal(Flan, menu.Editor.ProductId);
        Assert.Equal("Postres", menu.SelectedCategory!.Name);
        Assert.True(Row(menu, "Flan").IsEdited);
    }

    // ── In the table ─────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task The_switch_takes_a_dish_off_sale()
    {
        using var app = new MenuHarness();
        var path = $"{ProductsPath}/{Croquetas}/availability";
        app.Api.OnData(path, false);
        var menu = await app.MenuAsync();

        app.Products[0] = Product(Croquetas, Starters, "Croquetas", 8.5m, available: false, stock: 12);
        Row(menu, "Croquetas").IsAvailable = false;
        await Eventually.UntilAsync(() => menu.Summary == "3 platos · 2 agotados");

        var request = app.Api.Requests.Single(r => r.Path == path);
        Assert.Equal((HttpMethod.Patch, "?isAvailable=false"), (request.Method, request.Query));
        Assert.Null(menu.ActionError);
    }

    [AvaloniaFact]
    public async Task A_switch_the_API_refuses_goes_back()
    {
        using var app = new MenuHarness();
        app.Api.On($"{ProductsPath}/{Gazpacho}/availability", _ => StubApi.Status(HttpStatusCode.Forbidden));
        var menu = await app.MenuAsync();

        var row = Row(menu, "Gazpacho");
        row.IsAvailable = false;
        await Eventually.UntilAsync(() => menu.ActionError is not null);

        Assert.True(row.IsAvailable);
        Assert.Equal("Gazpacho: Tu usuario no puede hacer este cambio.", menu.ActionError);
    }

    [AvaloniaFact]
    public async Task A_dish_without_stock_needs_stock_to_come_back()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        menu.SelectedCategory = menu.Categories[1];
        var row = Row(menu, "Flan");

        row.IsAvailable = true;
        await Eventually.UntilAsync(() => menu.ActionError is not null);
        Assert.False(row.IsAvailable);
        Assert.DoesNotContain(app.Api.Requests, r => r.Method == HttpMethod.Patch);

        app.Api.OnData($"{ProductsPath}/{Flan}/stock", new { currentQuantity = 6, isLowStock = false, lowStockThreshold = 5, isAvailable = true });
        app.Products[2] = Product(Flan, Desserts, "Flan", 4m, stock: 6);
        row.StockText = "6";
        await menu.CommitStockAsync(row);

        Assert.Equal(("6", true), (row.StockText, row.IsAvailable));
        Assert.Null(menu.ActionError);
    }

    [AvaloniaTheory]
    [InlineData("doce")]
    [InlineData("-1")]
    [InlineData("1,5")]
    public async Task A_stock_that_is_not_a_number_is_not_sent(string typed)
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        var row = Row(menu, "Croquetas");

        row.StockText = typed;
        await menu.CommitStockAsync(row);

        Assert.Equal("12", row.StockText);
        Assert.Contains("número entero", menu.ActionError);
        Assert.DoesNotContain(app.Api.Requests, r => r.Method == HttpMethod.Put);
    }

    [AvaloniaFact]
    public async Task An_empty_stock_stops_counting()
    {
        using var app = new MenuHarness();
        var sent = new List<string>();
        app.Api.OnAsync($"{ProductsPath}/{Croquetas}/stock", async request =>
        {
            sent.Add(await request.Content!.ReadAsStringAsync());
            return StubApi.Data(new { currentQuantity = (int?)null, isLowStock = false, lowStockThreshold = 5, isAvailable = true });
        });
        var menu = await app.MenuAsync();
        app.Products[0] = Product(Croquetas, Starters, "Croquetas", 8.5m);

        var row = Row(menu, "Croquetas");
        row.StockText = "";
        await menu.CommitStockAsync(row);

        Assert.Equal(["{\"quantity\":null}"], sent);
        Assert.Null(row.StockQuantity);
    }

    [AvaloniaFact]
    public async Task What_is_being_typed_survives_a_refresh()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        var row = Row(menu, "Croquetas");

        row.StockText = "1";
        app.Products[0] = Product(Croquetas, Starters, "Croquetas", 8.5m, stock: 11);
        await menu.RefreshAsync();

        Assert.Equal(("1", 11), (row.StockText, row.StockQuantity));
    }

    // ── Categories ───────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task A_new_category_goes_last_and_is_the_one_on_show()
    {
        using var app = new MenuHarness();
        app.Categories.RemoveAt(1);
        var menu = await app.MenuAsync();

        menu.NewCategoryCommand.Execute(null);
        Assert.False(menu.CategoryDialog.ConfirmCommand.CanExecute(null));
        menu.CategoryDialog.Name = " Postres ";
        app.Categories.Add(Category(Desserts, "Postres", 1));
        await menu.CategoryDialog.ConfirmCommand.ExecuteAsync(null);

        var body = app.Body($"POST {CategoriesPath}");
        Assert.Equal(("Postres", 1), (body.GetProperty("name").GetString(), body.GetProperty("sortOrder").GetInt32()));
        Assert.False(menu.CategoryDialog.IsOpen);
        Assert.Equal("Postres", menu.SelectedCategory!.Name);
    }

    [AvaloniaFact]
    public async Task A_category_is_renamed_and_hidden()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        var path = $"PUT {CategoriesPath}/{Starters}";

        menu.RenameCategoryCommand.Execute(null);
        menu.CategoryDialog.Name = "Para picar";
        app.Categories[0] = Category(Starters, "Para picar", 0);
        await menu.CategoryDialog.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal("Para picar", app.Body(path).GetProperty("name").GetString());
        Assert.Equal("Para picar", menu.SelectedCategory!.Name);

        app.Sent.Clear();
        app.Categories[0] = Category(Starters, "Para picar", 0, hidden: true);
        await menu.ToggleHiddenCommand.ExecuteAsync(null);
        Assert.True(app.Body(path).GetProperty("isHidden").GetBoolean());
        Assert.Equal((true, "Mostrar"), (menu.SelectedCategory!.IsHidden, menu.HideLabel));
    }

    [AvaloniaFact]
    public async Task Moving_a_category_saves_the_whole_order()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        Assert.False(menu.MoveUpCommand.CanExecute(null));

        app.Categories[0] = Category(Starters, "Entrantes", 1);
        app.Categories[1] = Category(Desserts, "Postres", 0);
        await menu.MoveDownCommand.ExecuteAsync(null);

        Assert.Equal([Desserts, Starters],
            app.Body($"PUT {CategoriesPath}/order").EnumerateArray().Select(e => e.GetProperty("categoryId").GetGuid()));
        Assert.Equal(["Postres", "Entrantes"], menu.Categories.Select(c => c.Name));
        Assert.Equal("Entrantes", menu.SelectedCategory!.Name);
        Assert.False(menu.MoveDownCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task An_order_that_is_not_saved_goes_back()
    {
        using var app = new MenuHarness();
        app.Refusals[CategoriesPath + "/order"] = StubApi.Status(HttpStatusCode.InternalServerError);
        var menu = await app.MenuAsync();

        await menu.MoveDownCommand.ExecuteAsync(null);

        Assert.Equal(["Entrantes", "Postres"], menu.Categories.Select(c => c.Name));
        Assert.StartsWith("No se ha guardado el orden.", menu.ActionError);
    }

    // ── The panel ────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task A_new_dish_is_sent_whole()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        menu.NewProductCommand.Execute(null);
        var editor = menu.Editor;
        Assert.Equal(14, editor.Allergens.Count);
        Assert.Equal("Entrantes", editor.SelectedCategory!.Name);

        editor.Name = " Ensaladilla ";
        editor.Description = "Con atún";
        editor.PriceText = "7,5";
        editor.Tags.Single(t => t.Label == "Sin gluten").IsChecked = true;
        editor.Allergens.Single(a => a.Label == "Huevos").IsChecked = true;
        editor.AddGroupCommand.Execute(null);
        editor.Groups[0].Name = "Tamaño";
        editor.Groups[0].Options[0].Name = "Grande";
        editor.Groups[0].Options[0].SupplementText = "2";
        await editor.SaveCommand.ExecuteAsync(null);

        var body = app.Body($"POST {ProductsPath}");
        Assert.Equal(("Ensaladilla", "Con atún", 7.5m, Starters),
            (body.GetProperty("name").GetString(), body.GetProperty("description").GetString(),
             body.GetProperty("price").GetDecimal(), body.GetProperty("categoryId").GetGuid()));
        Assert.Equal(["GlutenFree"], Names(body.GetProperty("tags")));
        Assert.Equal(["Huevos"], Names(body.GetProperty("allergens")));
        var group = app.Body($"PUT {ProductsPath}/{Created}/options")[0];
        Assert.Equal("single", group.GetProperty("selection").GetString());
        Assert.Equal(2m, group.GetProperty("options")[0].GetProperty("supplement").GetDecimal());
        Assert.False(editor.IsOpen);
    }

    [AvaloniaTheory]
    [InlineData("", "5", "Escribe el nombre del plato.")]
    [InlineData("Sopa", "gratis", "Escribe un precio mayor que cero, como 12,50.")]
    [InlineData("Sopa", "0", "Escribe un precio mayor que cero, como 12,50.")]
    public async Task What_the_API_would_refuse_is_said_before_sending_it(string name, string price, string message)
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        menu.NewProductCommand.Execute(null);

        menu.Editor.Name = name;
        menu.Editor.PriceText = price;
        await menu.Editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal(message, menu.Editor.Error);
        Assert.Empty(app.Sent);
    }

    [AvaloniaFact]
    public async Task Changing_a_dish_keeps_its_allergens_and_leaves_its_options_alone()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        await OpenAsync(menu, "Croquetas");
        Assert.Equal(["Gluten", "Lácteos", "Kiwi"], menu.Editor.Allergens.Where(a => a.IsChecked).Select(a => a.Label));
        Assert.Equal("8,50", menu.Editor.PriceText);
        Assert.False(menu.Editor.IsDirty);

        menu.Editor.PriceText = "9";
        menu.Editor.Description = "";
        await menu.Editor.SaveCommand.ExecuteAsync(null);

        var body = app.Body($"PUT {ProductsPath}/{Croquetas}");
        Assert.Equal((9m, ""), (body.GetProperty("price").GetDecimal(), body.GetProperty("description").GetString()));
        Assert.Equal(["Gluten", "Lácteos", "Kiwi"], Names(body.GetProperty("allergens")));
        Assert.Single(app.Sent);
    }

    [AvaloniaFact]
    public async Task Saving_again_after_the_options_failed_does_not_create_the_dish_twice()
    {
        using var app = new MenuHarness();
        app.Refusals[$"{ProductsPath}/{Created}/options"] = StubApi.Status(HttpStatusCode.UnprocessableEntity);
        var menu = await app.MenuAsync();
        menu.NewProductCommand.Execute(null);
        menu.Editor.Name = "Sopa";
        menu.Editor.PriceText = "5";
        menu.Editor.AddGroupCommand.Execute(null);
        menu.Editor.Groups[0].Name = "Tamaño";
        menu.Editor.Groups[0].Options[0].Name = "Grande";

        await menu.Editor.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("El plato está guardado, pero sus opciones no.", menu.Editor.Error);
        Assert.True(menu.Editor.IsOpen);

        app.Refusals.Clear();
        await menu.Editor.SaveCommand.ExecuteAsync(null);
        Assert.False(menu.Editor.IsOpen);
        Assert.Single(app.Sent, s => s.Request == $"POST {ProductsPath}");
        Assert.Single(app.Sent, s => s.Request == $"PUT {ProductsPath}/{Created}");
    }

    [AvaloniaFact]
    public async Task A_photo_is_uploaded_when_the_dish_is_saved()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        await OpenAsync(menu, "Croquetas");

        menu.Editor.PickPhoto("no es una foto"u8.ToArray());
        Assert.Equal(MenuFormat.PhotoUnsupported, menu.Editor.PhotoError);
        menu.Editor.PickPhoto(new byte[MenuFormat.MaxPhotoBytes + 1]);
        Assert.Equal(MenuFormat.PhotoTooLarge, menu.Editor.PhotoError);
        Assert.False(menu.Editor.IsDirty);

        menu.Editor.PickPhoto(Png);
        Assert.Null(menu.Editor.PhotoError);
        Assert.NotNull(menu.Editor.Photo);
        Assert.Empty(app.Sent);
        await menu.Editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal(["POST api/v1/menu/images", $"PUT {ProductsPath}/{Croquetas}"], app.Sent.Select(s => s.Request));
        Assert.Equal("/api/v1/media/t/photo.png", app.Body($"PUT {ProductsPath}/{Croquetas}").GetProperty("imageUrl").GetString());
    }

    [AvaloniaFact]
    public async Task Photos_are_read_without_the_staff_token()
    {
        using var app = new MenuHarness();
        app.Api.On("api/v1/media/t/a.png", _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Png) });
        app.Products[0] = Product(Croquetas, Starters, "Croquetas", 8.5m, imageUrl: "/api/v1/media/t/a.png");
        var menu = await app.MenuAsync();
        await Eventually.UntilAsync(() => Row(menu, "Croquetas").Photo is not null);

        await menu.RefreshAsync();
        Assert.Null(app.Api.Requests.Single(r => r.Path == "api/v1/media/t/a.png").BearerToken);
    }

    [AvaloniaFact]
    public async Task Unsaved_changes_are_not_lost_without_asking()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        await OpenAsync(menu, "Croquetas");
        menu.Editor.Name = "Croquetas caseras";

        menu.EditProductCommand.Execute(Row(menu, "Gazpacho"));
        Assert.True(menu.Confirm.IsOpen);
        menu.Confirm.CancelCommand.Execute(null);
        Assert.Equal((Croquetas, "Croquetas caseras"), (menu.Editor.ProductId!.Value, menu.Editor.Name));

        // A refresh of the menu behind it is no reason to ask, nor to lose them.
        app.Categories.Add(Category(Guid.NewGuid(), "Bebidas", 2));
        await menu.RefreshAsync();
        Assert.Equal(("Croquetas caseras", "Entrantes"), (menu.Editor.Name, menu.Editor.SelectedCategory!.Name));

        menu.CloseEditorCommand.Execute(null);
        await menu.Confirm.ConfirmCommand.ExecuteAsync(null);
        Assert.False(menu.Editor.IsOpen);
    }

    [AvaloniaFact]
    public async Task Duplicating_opens_the_copy()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        await OpenAsync(menu, "Croquetas");

        app.Products.Add(Product(Created, Starters, "Croquetas (copia)", 8.5m, available: false));
        menu.DuplicateProductCommand.Execute(null);
        await Eventually.UntilAsync(() => menu.Products.Any(p => p.Id == Created));

        Assert.Equal("Croquetas (copia)", app.Body($"POST {ProductsPath}/{Croquetas}/duplicate").GetProperty("name").GetString());
        Assert.Equal(Created, menu.Editor.ProductId);
        Assert.True(Row(menu, "Croquetas (copia)").IsEdited);
    }

    [AvaloniaFact]
    public async Task Deleting_asks_first()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        await OpenAsync(menu, "Croquetas");

        menu.DeleteProductCommand.Execute(null);
        Assert.Equal("¿Eliminar «Croquetas»?", menu.Confirm.Title);
        Assert.Empty(app.Sent);

        app.Products.RemoveAt(0);
        await menu.Confirm.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal([$"DELETE {ProductsPath}/{Croquetas}"], app.Sent.Select(s => s.Request));
        Assert.Equal(["Gazpacho"], Shown(menu));
        Assert.False(menu.Editor.IsOpen);
    }

    [Theory]
    [InlineData("", null, true)]
    [InlineData(" ", null, true)]
    [InlineData(" 7 ", 7, true)]
    [InlineData("0", 0, true)]
    [InlineData("123456", null, false)]
    public void Stock_is_read_as_typed(string typed, int? quantity, bool valid)
    {
        Assert.Equal(valid, MenuFormat.TryParseStock(typed, out var read));
        Assert.Equal(quantity, read);
    }

    [Fact]
    public void An_option_group_is_checked_before_sending_it()
    {
        var group = new OptionGroupEditViewModel(null, _ => { });
        Assert.Equal("Pon un nombre a cada grupo de opciones.", group.Problem());
        group.Name = "Extras";
        Assert.Equal("Pon un nombre a cada opción de «Extras».", group.Problem());
        group.Options[0].Name = "Queso";
        group.IsMultiple = true;
        group.MaxText = "2";
        Assert.StartsWith("En «Extras» se pueden elegir entre 1 y 1.", group.Problem());
        group.MaxText = "";
        Assert.Null(group.Problem());

        var sent = group.ToInput();
        Assert.Equal(("multiple", (int?)null), (sent.Selection, sent.MaxSelections));
        Assert.Equal(new ProductOptionInput(null, "Queso", 0m, true), sent.Options[0]);
    }

    // ── On screen ────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task The_screen_draws_the_menu_and_works_from_the_table()
    {
        using var app = new MenuHarness();
        var stock = new List<string>();
        app.Api.OnAsync($"{ProductsPath}/{Croquetas}/stock", async request =>
        {
            stock.Add(await request.Content!.ReadAsStringAsync());
            return StubApi.Data(new { currentQuantity = 3, isLowStock = true, lowStockThreshold = 5, isAvailable = true });
        });
        app.Api.OnData($"{ProductsPath}/{Gazpacho}/availability", false);
        var menu = await app.MenuAsync();
        var window = new Window { Width = 1280, Height = 800, Content = new MenuView { DataContext = menu } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var view = (MenuView)window.Content!;

        // Stock: typed and Enter.
        var box = view.GetVisualDescendants().OfType<TextBox>()
            .First(t => t.Classes.Contains("stock") && t.DataContext == Row(menu, "Croquetas"));
        box.Focus();
        box.SelectAll();
        app.Products[0] = Product(Croquetas, Starters, "Croquetas", 8.5m, stock: 3);
        window.KeyTextInput("3");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Eventually.UntilAsync(() => Row(menu, "Croquetas").StockQuantity == 3);
        Assert.Equal(["{\"quantity\":3}"], stock);

        // The switch, with its state in words.
        Dispatcher.UIThread.RunJobs();
        var toggle = view.GetVisualDescendants().OfType<ToggleSwitch>().First(t => t.DataContext == Row(menu, "Gazpacho"));
        Assert.Contains(toggle.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Disponible" && t.IsEffectivelyVisible);
        app.Products[1] = Product(Gazpacho, Starters, "Gazpacho", 5.5m, available: false);
        toggle.IsChecked = false;
        await Eventually.UntilAsync(() => menu.Summary.EndsWith("2 agotados", StringComparison.Ordinal));
        Dispatcher.UIThread.RunJobs();
        Assert.False(Row(menu, "Gazpacho").IsAvailable);
        Assert.Contains(toggle.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Agotado" && t.IsEffectivelyVisible);

        // The panel takes the place of the categories, and everything in it fits.
        await OpenAsync(menu, "Croquetas");
        Dispatcher.UIThread.RunJobs();
        Assert.False(view.FindControl<Border>("CategoryPanel")!.IsEffectivelyVisible);
        var panel = view.GetVisualDescendants().OfType<ProductEditorPanel>().Single();
        Assert.True(panel.IsEffectivelyVisible);
        Assert.Equal(15, panel.FindControl<ItemsControl>("AllergenChoices")!.GetVisualDescendants().OfType<CheckBox>().Count());
        Assert.True(panel.FindControl<Button>("SaveButton")!.Bounds.Height >= 56);

        menu.CloseEditorCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(menu.Confirm.IsOpen);
        Assert.True(view.FindControl<Border>("CategoryPanel")!.IsEffectivelyVisible);

        menu.NewCategoryCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(view.FindControl<ModalDialog>("CategoryDialog")!.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Dragging_a_category_saves_the_order()
    {
        using var app = new MenuHarness();
        var menu = await app.MenuAsync();
        var window = new Window { Width = 1280, Height = 800, Content = new MenuView { DataContext = menu } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var list = ((MenuView)window.Content!).FindControl<ListBox>("CategoryList")!;
        Point Middle(int i)
        {
            var row = list.ContainerFromIndex(i)!;
            return row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
        }

        var (first, second) = (Middle(0), Middle(1));
        app.Categories[0] = Category(Starters, "Entrantes", 1);
        app.Categories[1] = Category(Desserts, "Postres", 0);
        window.MouseDown(first, MouseButton.Left);
        window.MouseMove(new Point(first.X, first.Y + 12));
        window.MouseMove(second);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Postres", "Entrantes"], menu.Categories.Select(c => c.Name));
        Assert.Empty(app.Sent);

        window.MouseUp(second, MouseButton.Left);
        await Eventually.UntilAsync(() => app.Sent.Count == 1);
        Assert.Equal([Desserts, Starters],
            app.Body($"PUT {CategoriesPath}/order").EnumerateArray().Select(e => e.GetProperty("categoryId").GetGuid()));
        Assert.Equal("Entrantes", menu.SelectedCategory!.Name);
        window.Close();
    }
}
