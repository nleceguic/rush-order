namespace RushOrder.Infrastructure.Push;

/// <summary>The ready notification in each language the customer app speaks.</summary>
public static class OrderReadyMessages
{
    public static (string Title, string Body) For(string language, string orderNumber, string? tableName)
    {
        var where = string.IsNullOrWhiteSpace(tableName) ? $"#{orderNumber}" : $"#{orderNumber} · {tableName}";
        return language switch
        {
            "ca" => ("La teva comanda és a punt", $"Comanda {where}. Te la portem a la taula."),
            "en" => ("Your order is ready", $"Order {where}. We're bringing it to your table."),
            "fr" => ("Votre commande est prête", $"Commande {where}. Nous l'apportons à votre table."),
            _    => ("Tu pedido está listo", $"Pedido {where}. Te lo llevamos a la mesa."),
        };
    }
}
