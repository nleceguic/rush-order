using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using Xunit;
using static RushOrder.Desktop.Avalonia.Tests.Support.KitchenHarness;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Settings;

public class SettingsViewModelTests
{
    [AvaloniaFact]
    public async Task It_opens_on_the_stations_of_the_restaurant_and_warns_of_dishes_nobody_cooks()
    {
        using var app = new KitchenHarness();

        var settings = await app.SettingsAsync();

        Assert.Equal(["Todas las partidas", "Caliente", "Fría"], settings.StationChoices.Select(s => s.Name));
        Assert.Null(settings.SelectedStation!.Id);
        Assert.Equal([Mains], settings.Stations[0].CategoryIds);
        Assert.Equal("Sin partida: Bebidas. Solo se ven en un terminal con todas las partidas.", settings.UnassignedMessage);

        settings.Stations[1].Categories.Single(c => c.Name == "Bebidas").IsChecked = true;
        Assert.Null(settings.UnassignedMessage);
    }

    [AvaloniaFact]
    public async Task The_terminals_station_and_volume_are_kept_for_the_next_run()
    {
        using var app = new KitchenHarness();
        var settings = await app.SettingsAsync();

        settings.SelectedStation = settings.StationChoices[2];
        settings.Terminal.Volume = 35;
        settings.Terminal.TestSoundCommand.Execute(null);

        Assert.Equal((Cold, 35), (app.NewPreferences().Current.KitchenStationId, app.NewPreferences().Current.SoundVolume));
        Assert.Equal([35], app.Sound.Volumes);
    }

    [AvaloniaFact]
    public async Task The_screens_where_a_new_order_sounds_are_kept_for_the_next_run()
    {
        using var app = new KitchenHarness();
        var settings = await app.SettingsAsync();

        Assert.Equal(["Inicio", "Mesas", "Pedidos", "Cocina", "Carta", "Ajustes"], settings.Terminal.SoundScreens.Select(s => s.Label));
        Assert.All(settings.Terminal.SoundScreens, s => Assert.True(s.IsOn));

        settings.Terminal.SoundScreens.Single(s => s.Label == "Mesas").IsOn = false;

        Assert.Equal([Routes.Tables], app.NewPreferences().Current.SilentScreens);
    }

    [AvaloniaFact]
    public async Task Saving_sends_the_stations_in_order_with_the_thresholds()
    {
        using var app = new KitchenHarness();
        var settings = await app.SettingsAsync();
        JsonElement sent = default;
        app.Api.OnAsync(SettingsPath, async request =>
        {
            sent = await request.Content!.ReadFromJsonAsync<JsonElement>();
            return StubApi.Data(KitchenHarness.Settings(8, 15));
        });

        settings.WarnAfterMinutes = 8;
        settings.LateAfterMinutes = 15;
        settings.RemoveStationCommand.Execute(settings.Stations[1]);
        settings.AddStationCommand.Execute(null);
        settings.Stations[1].Name = " Barra ";
        await settings.SaveCommand.ExecuteAsync(null);

        Assert.Equal((8, 15), (sent.GetProperty("warnAfterMinutes").GetInt32(), sent.GetProperty("lateAfterMinutes").GetInt32()));
        var stations = sent.GetProperty("stations").EnumerateArray().ToList();
        Assert.Equal(["Caliente", "Barra"], stations.Select(s => s.GetProperty("name").GetString()));
        Assert.Equal(Hot, stations[0].GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, stations[1].GetProperty("id").ValueKind);
        Assert.Equal("Cambios guardados.", settings.SavedMessage);
    }

    [AvaloniaTheory]
    [InlineData(18, "Fría", "El aviso rojo tiene que llegar después del amarillo.")]
    [InlineData(10, " ", "Pon un nombre a cada partida.")]
    [InlineData(10, "caliente", "Hay dos partidas con el mismo nombre.")]
    public async Task What_the_API_would_refuse_is_said_before_sending_it(int warn, string secondName, string message)
    {
        using var app = new KitchenHarness();
        var settings = await app.SettingsAsync();
        var requests = app.Api.Requests.Count;

        settings.WarnAfterMinutes = warn;
        settings.Stations[1].Name = secondName;
        await settings.SaveCommand.ExecuteAsync(null);

        Assert.Equal(message, settings.FormError);
        Assert.Equal(requests, app.Api.Requests.Count);
    }

    [AvaloniaFact]
    public async Task A_failed_save_keeps_what_was_typed()
    {
        using var app = new KitchenHarness();
        var settings = await app.SettingsAsync();
        app.Api.On(SettingsPath, _ => StubApi.Status(HttpStatusCode.InternalServerError));

        settings.Stations[0].Name = "Plancha";
        await settings.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Plancha", settings.Stations[0].Name);
        Assert.NotNull(settings.FormError);
        Assert.Null(settings.SavedMessage);
    }
}
