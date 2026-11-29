# Queue Simulator (Blazor, .NET 8)

Discrete event simulation: 1 or more servers, FIFO or priority queue (preemptive or not).
Arrivals: Poisson. Service: exponential or uniform. Random numbers: generated (with a seed) or typed.

Run:  dotnet run   (then open the URL shown in the terminal)

- Simulation.cs               all the logic (random numbers, clock, queue rules, measures)
- Components/Pages/Home.razor the screen (inputs, Gantt chart, tables)
- wwwroot/app.css             light theme
- Program.cs, App.razor, Routes.razor, _Imports.razor, SimApp.csproj   standard setup
