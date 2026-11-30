# Backend TecFast ASP.NET Core

API sobre .NET 10 organizada siguiendo la separación por capas del repositorio [Diarso](https://github.com/alejandro9-9/Diarso):

- `TecFast.Domain`: entidades de negocio (`Cita`, `CotizacionReparacion`, `ModeloDispositivo`, `ServicioReparacion`, `PrecioReparacionModelo`, `BloqueHorario`), reglas y la clase base `Entidad` con `Guid`.
- `TecFast.Application`: casos de uso, DTOs y contratos de repositorio. No depende de EF Core ni SQLite.
- `TecFast.Infrastructure`: `ContextoTecFast`, configuración EF Core, repositorios específicos y repositorio genérico; implementa los contratos de Aplicación.
- `TecFast.Api`: rutas HTTP, autenticación por tokens y composición de dependencias (`MapeadorRutas.cs`).

Los nombres de carpetas y archivos de negocio también están en español: `Entidades/`, `Abstracciones/`, `Repositorios/`, `Persistencia/`, `ServicioCitas.cs`, `ServicioCotizaciones.cs` y `ServicioAdministracion.cs`.

Las dependencias apuntan hacia el núcleo: API e Infraestructura dependen de Aplicación, y Aplicación depende de Dominio. Dominio no conoce EF Core. Los repositorios traducen entidades a DTOs para mantener la forma de respuesta que consume React. Las rutas HTTP y los nombres JSON se mantienen estables aunque las clases internas estén en español.

El chat es determinístico y sin créditos de IA: `symptom_rules.csv` contiene frases, variantes, preguntas aclaratorias, respuestas frecuentes y consejos de seguridad; `device_rules.csv` contiene alias de marcas y patrones de modelos. Para marcas y reparaciones disponibles, consulta el catálogo activo en la base de datos. Añade datos a los CSV para ampliar lo que reconoce; no agregues información comercial que la tienda no haya confirmado.

Los precios de `model_repair_prices.csv` son referencias de mercado para un taller independiente, no tarifas oficiales ni cotizaciones finales. Se muestran para orientar al cliente y pueden cambiar según la calidad y disponibilidad del repuesto y el diagnóstico técnico. La versión vigente se identifica con `MERCADO-2026-11-09`.

Ejecuta desde `TecFast.Api`:

```powershell
$env:ADMIN_TOKEN="<clave-aleatoria-exclusiva-para-admin>"
$env:FRONTEND_ORIGIN="http://localhost:5173"
$env:GOOGLE_CLIENT_ID="925921163479-s4j855g8ql34pbt3dnqd663r5gfuvnnf.apps.googleusercontent.com"
dotnet run --urls http://localhost:8000
```

La API usa EF Core con PostgreSQL mediante Npgsql. Configura `DATABASE_URL` con la cadena de conexión de Neon (se acepta el formato `postgresql://...` que entrega Neon o el formato de parámetros de Npgsql). En el primer arranque crea las tablas y carga el catálogo, modelos y precios iniciales desde los CSV; las cargas son idempotentes. Las entidades y sus relaciones usan claves `Guid`.

`ADMIN_TOKEN` es una clave de recuperación para las rutas de administración y debe mantenerse secreta. Las rutas del técnico requieren su sesión de usuario; la API no usa claves predeterminadas.

Las cuentas nuevas reciben el rol `client`. Las rutas de citas de `/api/staff` requieren la sesión Bearer de una cuenta con rol `staff`; `/api/admin` acepta una cuenta `admin` o `ADMIN_TOKEN`. El permiso se consulta en la base en cada solicitud. El administrador busca cuentas en `GET /api/admin/users`, con `search` y `role` opcionales; el rol (`client`, `staff` o `admin`) se filtra antes de paginar. Asigna roles mediante `PATCH /api/admin/users/{id}/role` y bloquea o desbloquea mediante `PATCH /api/admin/users/{id}/block`. El bloqueo revoca las sesiones existentes. Para asignar el primer administrador, usa temporalmente `ADMIN_TOKEN` y eleva una cuenta registrada. La API impide que un administrador retire su propio rol o bloquee su propia cuenta y protege al último administrador activo.

Las citas pendientes sin técnico forman una cola común. `GET /api/staff/appointments` devuelve esa cola y las citas que tomó el técnico autenticado, excepto las solicitudes disponibles que se cruzan con una cita que ya tomó. `POST /api/staff/appointments/{id}/claim` asigna una solicitud de forma atómica y reserva una hora en la agenda de ese técnico; si otro técnico se adelantó o el técnico ya está ocupado en esa hora, responde `409`. Otro técnico libre todavía puede tomar una solicitud en ese horario. El técnico asignado puede confirmar o cancelar con `PATCH /api/staff/appointments/{id}`, o devolver una solicitud aún pendiente a la cola con `POST /api/staff/appointments/{id}/release`. `GET /api/admin/appointments` incluye `technician_id` y `technician_name`; si no hay asignación, ambos son nulos. El inicializador añade la columna `technician_id` a bases existentes sin borrar citas.

Una cita confirmada puede cerrarse por el técnico asignado con `POST /api/staff/appointments/{id}/complete` (`final_price` y `service_detail`) o con `POST /api/staff/appointments/{id}/close-without-service` (`reason`). Ambos cierres son únicos y solo aceptan citas confirmadas. El cierre con servicio guarda precio final y detalle; la parte del técnico es el 30 % de ese precio, redondeada por servicio a céntimos. `GET /api/admin/revenue` suma únicamente servicios cerrados con precio final y muestra ingresos totales, partes de los técnicos, parte del taller y el detalle por técnico y cita. Los cierres sin reparación quedan con estado `no_service`, sin precio final ni comisión; si no hay servicios cobrados, los importes del informe son cero. El inicializador agrega `final_price`, `service_detail` y `completed_at` sin borrar datos existentes.

Las cuentas creadas con correo aún no verifican la propiedad de esa dirección. Antes de asignarles permisos de técnico o administrador, el taller debe confirmar la identidad de la persona por otro medio. La verificación de correo sigue pendiente.

Para iniciar la administración sin mostrar una clave en la interfaz, configura `BOOTSTRAP_ADMIN_EMAIL` en Render con el correo de una cuenta de Google verificada. Si todavía no existe ningún administrador, el primer inicio de sesión de Google con ese correo recibirá el rol `admin` en la base de datos. El inicio con contraseña no activa esta regla porque el correo convencional aún no está verificado. Después, el administrador asigna los demás roles desde el panel. `ADMIN_TOKEN` permanece como acceso de recuperación solo por API durante la transición.

Google Auth usa `GOOGLE_CLIENT_ID` para verificar la firma y la audiencia del ID token recibido. La primera sesión crea un usuario con rol `client`; el backend emite una sesión propia de siete días y solo almacena su hash. La cotización y reserva como invitado siguen disponibles. Una cita solicitada con sesión iniciada queda asociada a la cuenta y aparece en `GET /api/me/appointments`; las reservas anteriores de invitado no se asocian por número o correo. El inicializador agrega las tablas de usuarios y sesiones y las columnas necesarias a bases Neon existentes sin eliminar citas o precios.

También se puede crear una cuenta de cliente mediante `POST /api/auth/register` (nombre, correo y contraseña de 8 caracteres como mínimo) e iniciar sesión con `POST /api/auth/email`. Las contraseñas se almacenan como hash PBKDF2 con sal y los intentos de acceso están limitados por IP. La reserva de invitado devuelve un `claim_token` de un solo uso; después de acceder, `POST /api/me/appointments/claim` permite vincular esa cita con la cuenta. El token de reclamo se guarda solo como hash y no aparece al listar citas. Las cuentas con Google y con correo no se fusionan automáticamente. El correo convencional aún no verifica la propiedad de la dirección: no uses esa dirección como prueba de propiedad de citas anteriores.

## Correo transaccional con Brevo

En Render configura `BREVO_API_KEY`, `BREVO_SENDER_EMAIL` (remitente verificado en Brevo), `BREVO_SENDER_NAME` y `FRONTEND_URL` (origen público de Vercel, sin ruta). La clave se usa solo en el backend; nunca la agregues como variable `VITE_`. Las variables aparecen en `render.yaml` como valores pendientes de configurar. En local, `FRONTEND_URL` puede ser `http://localhost:5173`.

`POST /api/auth/password/forgot` recibe `{ "email": "..." }` y responde igual si la cuenta existe o no. Para cuentas activas que usan contraseña, Brevo envía un código aleatorio de seis dígitos válido durante diez minutos. `POST /api/auth/password/reset` recibe `{ "email": "...", "code": "000000", "password": "..." }`, cambia la contraseña y revoca las sesiones anteriores. El código se puede usar una sola vez y se almacena como HMAC con sal aleatoria; configura `RESET_CODE_SECRET` con un valor aleatorio exclusivo de al menos 32 caracteres en Render, además de `BREVO_API_KEY` y un remitente verificado. No copies este secreto al frontend ni lo cambies mientras haya códigos vigentes. Sin correo o secreto configurado, la API responde 503.

Cada código admite como máximo cinco intentos y los fallos se acumulan por cuenta durante una hora, incluso si se solicita otro código. Se permiten hasta tres solicitudes por cuenta por hora y un reenvío como máximo cada dos minutos. Ambos endpoints también tienen un límite de cinco solicitudes por IP cada quince minutos. Los enlaces de recuperación emitidos por la versión anterior dejan de ser válidos con este cambio.

Las citas vinculadas a una cuenta usan el correo de esa cuenta; las reservas de invitados pueden indicar `customer_email` para recibir avisos sin registrarse. Al confirmar, se indica el nombre del técnico que tomó la solicitud; al completar el servicio, se agradece al cliente y se incluyen el trabajo realizado y el precio final. También hay avisos para solicitudes, rechazos, cierres sin reparación y reservas de invitado vinculadas después de registrarse. Las reservas anteriores sin cuenta ni correo no tienen destinatario. Si Brevo falla, la cita se conserva y el error se registra en el backend; estos avisos de cambio de estado no se reintentan automáticamente.

El recordatorio se envía al correo de la cuenta o al correo indicado por el invitado una hora antes de la cita confirmada. Si se confirma o vincula cuando falta menos de una hora, se envía de inmediato. Si la cita se cierra antes, la API intenta cancelar el mensaje programado. Brevo solo permite programar con hasta 72 horas de anticipación; por eso las citas más lejanas quedan pendientes en PostgreSQL y se programan cuando se acercan. El estado del recordatorio se guarda en `reminder_message_id` y `reminder_sent_at`; el inicializador añade ambas columnas sin borrar citas anteriores. Las entregas están sujetas a la disponibilidad de Brevo.

Para activar la revisión periódica, configura el mismo valor aleatorio largo como `REMINDER_JOB_TOKEN` en Render y como secreto del repositorio GitHub. Agrega la variable de repositorio `REMINDER_API_URL` con el origen público de Render (por ejemplo, `https://tecfast-api-5n76.onrender.com`, sin ruta). El workflow `.github/workflows/plan-reminders.yml` llama cada seis horas a `POST /api/internal/reminders/plan` con el encabezado `X-Reminder-Token`; también admite ejecución manual. GitHub ejecuta los workflows programados desde la rama predeterminada, así que este archivo debe llegar a `main` para activar el cron. El endpoint devuelve `401` si el token no coincide y `503` si falta la configuración.

Render publica esta API como servicio Docker. La base de datos vive en Neon, separada del contenedor, por lo que los datos no dependen del sistema de archivos efímero de Render. En Render configura `DATABASE_URL`, `ADMIN_TOKEN` y `FRONTEND_ORIGIN`.

## Despliegue en Render + Neon

1. Crea un proyecto PostgreSQL en Neon y copia la cadena pooled desde **Connect**.
2. En el servicio `tecfast-api` de Render agrega esa cadena como `DATABASE_URL`.
3. Configura `FRONTEND_ORIGIN` con la URL final de Vercel.
4. Configura `ADMIN_TOKEN` y `GOOGLE_CLIENT_ID`; los técnicos acceden con su propia cuenta y rol.
5. Despliega el backend; `EnsureCreated()` crea las tablas y el inicializador carga los CSV.
