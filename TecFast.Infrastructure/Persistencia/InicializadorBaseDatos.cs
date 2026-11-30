using System.Globalization;
using TecFast.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace TecFast.Infrastructure.Persistencia;

public sealed class InicializadorBaseDatos(ContextoTecFast db)
{
    private const string PrecioMercadoVersion = "MERCADO-2026-11-09";

    public void Inicializar()
    {
        db.Database.EnsureCreated();
        AsegurarEsquemaAutenticacion();
        CargarCatalogoInicial();
    }

    private void AsegurarEsquemaAutenticacion()
    {
        // EnsureCreated does not update an existing Neon database. Keep this additive patch
        // idempotent so appointments and prices already stored there are preserved.
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS users (
                id uuid PRIMARY KEY,
                google_subject varchar(255) UNIQUE,
                password_hash varchar(256) NULL,
                email varchar(320) NOT NULL,
                name varchar(160) NOT NULL,
                role varchar(20) NOT NULL DEFAULT 'client',
                is_blocked boolean NOT NULL DEFAULT false,
                created_at timestamp with time zone NOT NULL
            );
            CREATE TABLE IF NOT EXISTS user_sessions (
                id uuid PRIMARY KEY,
                user_id uuid NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                token_hash varchar(64) NOT NULL UNIQUE,
                expires_at timestamp with time zone NOT NULL
            );
            CREATE TABLE IF NOT EXISTS password_reset_tokens (
                id uuid PRIMARY KEY,
                user_id uuid NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                token_hash varchar(64) NOT NULL UNIQUE,
                expires_at timestamp with time zone NOT NULL,
                created_at timestamp with time zone NOT NULL,
                used_at timestamp with time zone NULL,
                failed_attempts integer NOT NULL DEFAULT 0
            );
            ALTER TABLE appointments ADD COLUMN IF NOT EXISTS user_id uuid NULL;
            ALTER TABLE appointments ADD COLUMN IF NOT EXISTS customer_email varchar(320) NULL;
            ALTER TABLE appointments ADD COLUMN IF NOT EXISTS claim_token_hash varchar(64) NULL;
            ALTER TABLE appointments ADD COLUMN IF NOT EXISTS technician_id uuid NULL;
            ALTER TABLE appointments ADD COLUMN IF NOT EXISTS final_price numeric(12,2) NULL;
            ALTER TABLE appointments ADD COLUMN IF NOT EXISTS service_detail varchar(1000) NULL;
            ALTER TABLE appointments ADD COLUMN IF NOT EXISTS completed_at timestamp with time zone NULL;
            ALTER TABLE appointments ADD COLUMN IF NOT EXISTS reminder_message_id varchar(255) NULL;
            ALTER TABLE appointments ADD COLUMN IF NOT EXISTS reminder_sent_at timestamp with time zone NULL;
            ALTER TABLE password_reset_tokens ADD COLUMN IF NOT EXISTS failed_attempts integer NOT NULL DEFAULT 0;
            DO $$ BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE lower(conname) = 'fk_appointments_users_technician_id') THEN
                    ALTER TABLE appointments ADD CONSTRAINT fk_appointments_users_technician_id
                        FOREIGN KEY (technician_id) REFERENCES users(id) ON DELETE SET NULL;
                END IF;
            END $$;
            ALTER TABLE users ALTER COLUMN google_subject DROP NOT NULL;
            ALTER TABLE users ADD COLUMN IF NOT EXISTS password_hash varchar(256) NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS ix_users_email_password ON users (lower(email)) WHERE password_hash IS NOT NULL;
            CREATE INDEX IF NOT EXISTS ix_appointments_user_id ON appointments(user_id);
            CREATE INDEX IF NOT EXISTS ix_appointments_technician_id ON appointments(technician_id);
            CREATE INDEX IF NOT EXISTS ix_password_reset_tokens_user_id ON password_reset_tokens(user_id);
            """);
    }

    private void CargarCatalogoInicial()
    {
        var root = AppContext.BaseDirectory;
        foreach (var row in LectorCsv.Read(Path.Combine(root, "catalog.csv")))
        {
            var code = row.GetValueOrDefault("code", "");
            if (!db.ServiciosReparacion.Any(x => x.Code == code))
            {
                var requiresDiagnosis = !bool.TryParse(row.GetValueOrDefault("requires_diagnosis"), out var parsed) || parsed;
                db.ServiciosReparacion.Add(new ServicioReparacion(code, row.GetValueOrDefault("name", ""), row.GetValueOrDefault("notes", ""), requiresDiagnosis));
            }
        }
        foreach (var row in LectorCsv.Read(Path.Combine(root, "known_models.csv")))
            AsegurarModelo(row.GetValueOrDefault("brand", ""), row.GetValueOrDefault("model", ""));
        foreach (var row in LectorCsv.Read(Path.Combine(root, "model_repair_prices.csv")))
        {
            var brand = row.GetValueOrDefault("brand", ""); var model = row.GetValueOrDefault("model", "");
            var device = AsegurarModelo(brand, model);
            var repairCode = row.GetValueOrDefault("repair_code", "");
            if (!decimal.TryParse(row.GetValueOrDefault("price"), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
                continue;

            var verifiedOn = row.GetValueOrDefault("verified_on", PrecioMercadoVersion);
            var existingPrice = db.PreciosReparacionModelo.FirstOrDefault(x => x.DeviceModelId == device.Id && x.RepairCode == repairCode);
            if (existingPrice is null)
                db.PreciosReparacionModelo.Add(new PrecioReparacionModelo(device.Id, repairCode, amount, "PEN", verifiedOn));
            else if (EsPrecioInicialAnterior(existingPrice.VerifiedOn))
                existingPrice.SetPrice(amount, "PEN", verifiedOn);
        }
        db.SaveChanges();
    }

    private ModeloDispositivo AsegurarModelo(string brand, string model)
    {
        var device = db.ModelosDispositivo.FirstOrDefault(x => x.Brand == brand && x.Model == model);
        if (device is not null) return device;
        device = new ModeloDispositivo(brand, model); db.ModelosDispositivo.Add(device); db.SaveChanges(); return device;
    }

    private static bool EsPrecioInicialAnterior(string verifiedOn)
    {
        if (string.Equals(verifiedOn, "SIMULADO", StringComparison.OrdinalIgnoreCase)) return true;
        return DateTime.TryParseExact(verifiedOn, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date) && date < new DateTime(2026, 11, 9);
    }
}




