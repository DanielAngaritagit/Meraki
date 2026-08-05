namespace ECommerce.Application.Common;

/// <summary>Envoltorio HTML compartido para los correos transaccionales — cada llamador solo arma su título y cuerpo.</summary>
public static class PlantillasCorreo
{
    public static string Envolver(string nombreTienda, string tituloInterno, string cuerpoInterno)
    {
        return $$"""
        <!doctype html>
        <html lang="es">
        <body style="font-family: Arial, sans-serif; background:#f5f5f5; padding:24px; margin:0;">
            <div style="max-width:560px;margin:0 auto;background:#ffffff;border-radius:8px;overflow:hidden;border:1px solid #e0e0e0;">
                <div style="background:#0d6efd;color:#ffffff;padding:16px 24px;">
                    <h1 style="margin:0;font-size:18px;">{{nombreTienda}}</h1>
                </div>
                <div style="padding:24px;color:#212529;">
                    <h2 style="font-size:16px;margin-top:0;">{{tituloInterno}}</h2>
                    {{cuerpoInterno}}
                </div>
                <div style="padding:16px 24px;background:#f8f9fa;color:#6c757d;font-size:12px;">
                    Este es un mensaje automático, por favor no respondas a este correo.
                </div>
            </div>
        </body>
        </html>
        """;
    }
}
