namespace Web.Contracts;

public static class OrderStatusText
{
    public static string Of(string status) => status switch
    {
        "Confirmed" => "Підтверджене",
        "Cancelled" => "Скасоване",
        _ => "Чернетка"
    };
}
