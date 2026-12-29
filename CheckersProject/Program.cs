// Program.cs - the starting point of the server. The program runs from top to bottom.

// 1. Prepare the server: read the settings (appsettings.json) and get ready to build.
var builder = WebApplication.CreateBuilder(args);

// 2. Build the actual web server, stored in the variable "app".
var app = builder.Build();

// 3. A rule: when the browser asks for the main page "/", answer with this text.
app.MapGet("/", () => "Hello World!");

// 4. Turn the server on. It keeps running and waiting for requests until we stop it.
app.Run();
