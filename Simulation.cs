using System.Globalization;

namespace SimApp;

public enum ServiceType { Exponential, Uniform }

// ---------------------------------------------------------------
// Everything the user can set on the screen
// ---------------------------------------------------------------
public class Settings
{
    public int Customers { get; set; } = 8;
    public int Servers { get; set; } = 1;
    public bool UsePriority { get; set; } = false;     // false = FIFO, true = priority queue
    public bool Preemptive { get; set; } = true;       // priority only: may a better priority interrupt a running customer?
    public bool GeneratePriorities { get; set; } = true; // priority only: draw a priority for each customer
    public int PriorityMin { get; set; } = 1;          // inclusive, 1 = highest
    public int PriorityMax { get; set; } = 3;          // inclusive
    public string Priorities { get; set; } = "";       // one per customer, 1 = highest, e.g. "2 1 2 1 3 1"

    public double ArrivalMean { get; set; } = 2.65;    // Poisson mean (minutes between arrivals)
    public bool FirstAtZero { get; set; } = true;      // first customer arrives at time 0

    public ServiceType Service { get; set; } = ServiceType.Exponential;
    public double ServiceMean { get; set; } = 7.45;    // exponential mean
    public double ServiceMin { get; set; } = 9;        // uniform a
    public double ServiceMax { get; set; } = 16;       // uniform b

    public bool ManualRandoms { get; set; } = false;   // false = generate them, true = user types them
    public int Seed { get; set; } = 1;
    public string ArrivalRandoms { get; set; } = "";
    public string ServiceRandoms { get; set; } = "";
}

// ---------------------------------------------------------------
// Result classes
// ---------------------------------------------------------------
public class Customer
{
    public int Id;
    public int Priority = 1;
    public double RandomArrival;   // random number used for the inter-arrival time (0 = none used)
    public int InterArrival;       // minutes since the previous customer
    public int Arrival;            // clock time of arrival
    public double RandomService;   // random number used for the service time
    public int Service;            // total service time needed
    public int Start = -1;         // clock time service FIRST began
    public int End;                // clock time service finished
    public int Remaining;          // service still to do (used while simulating)
    public int Turnaround;         // End - Arrival
    public int Wait;               // Turnaround - Service
    public int Response;           // Start - Arrival
}

// One block of the Gantt chart: a customer on a server from Start to End
public class Segment
{
    public int Server;
    public int CustomerId;
    public int Priority;
    public int Start;
    public int End;
}

public class PriorityRow
{
    public int Priority;
    public int Count;
    public double AvgTurnaround;
    public double AvgWait;
    public double AvgResponse;
    public double AvgService;
}

public class Report
{
    public int TotalTime;
    public double AvgInterArrival;
    public double AvgService;
    public double AvgTurnaround;
    public double AvgWait;
    public double AvgResponse;
    public double ProbWait;            // share of customers who had to wait
    public double AvgQueueLength;      // total waiting minutes / total time
    public double Utilization;         // busy time / (servers x total time)
    public double[] ServerUtilization = new double[0];
    public List<PriorityRow> ByPriority = new List<PriorityRow>();
}

public class SimResult
{
    public int Servers;
    public bool UsePriority;
    public List<Customer> Customers = new List<Customer>();
    public List<Segment> Segments = new List<Segment>();
    public List<double> CumTable = new List<double>();   // Poisson cumulative probabilities
    public Report Report = new Report();
}

// ---------------------------------------------------------------
// The simulator
// ---------------------------------------------------------------
public static class Simulator
{
    public static SimResult Run(Settings s)
    {
        CheckSettings(s);

        Random rng = new Random(s.Seed);
        List<double> cum = PoissonTable(s.ArrivalMean);

        // 1. Create the customers (random numbers -> arrival and service times)
        List<Customer> customers = MakeCustomers(s, cum, rng);

        // 2. Run the clock (queue rules, servers, preemption)
        List<Segment> segments = new List<Segment>();
        RunClock(s, customers, segments);

        // 3. Turnaround, wait and response for each customer
        foreach (Customer c in customers)
        {
            c.Turnaround = c.End - c.Arrival;
            c.Wait = c.Turnaround - c.Service;
            c.Response = c.Start - c.Arrival;
        }

        SimResult result = new SimResult();
        result.Servers = s.Servers;
        result.UsePriority = s.UsePriority;
        result.Customers = customers;
        result.Segments = segments;
        result.CumTable = cum;
        result.Report = MakeReport(s, customers, segments);
        return result;
    }

    // ---------- checks ----------
    static void CheckSettings(Settings s)
    {
        if (s.Customers < 1 || s.Customers > 1000)
            throw new ArgumentException("Customers must be between 1 and 1000.");
        if (s.Servers < 1 || s.Servers > 10)
            throw new ArgumentException("Servers must be between 1 and 10.");
        if (s.ArrivalMean <= 0)
            throw new ArgumentException("Arrival mean must be greater than 0.");
        if (s.Service == ServiceType.Exponential && s.ServiceMean <= 0)
            throw new ArgumentException("Service mean must be greater than 0.");
        if (s.Service == ServiceType.Uniform && (s.ServiceMin < 0 || s.ServiceMax <= s.ServiceMin))
            throw new ArgumentException("For uniform service, max must be greater than min (and min at least 0).");
        if (s.UsePriority && s.GeneratePriorities)
        {
            if (s.PriorityMin < 1)
                throw new ArgumentException("Priority range must start at 1 or higher (1 = highest).");
            if (s.PriorityMax < s.PriorityMin)
                throw new ArgumentException("Priority range maximum must be at least the minimum.");
        }
    }

    // ---------- random numbers ----------
    // Either generated (0.0001 ... 0.9999) or typed by the user
    static List<double> GetRandoms(bool manual, string text, int count, Random rng, string name)
    {
        List<double> list = new List<double>();

        if (manual)
        {
            List<double> typed = ParseNumbers(text);
            if (typed.Count < count)
                throw new ArgumentException("Please enter " + count + " " + name + " random numbers (you entered " + typed.Count + ").");

            for (int i = 0; i < count; i++)
            {
                if (typed[i] <= 0 || typed[i] > 1)
                    throw new ArgumentException("Random numbers must be above 0 and at most 1.");
                list.Add(typed[i]);
            }
        }
        else
        {
            for (int i = 0; i < count; i++)
                list.Add(rng.Next(1, 10000) / 10000.0);
        }
        return list;
    }

    static List<double> ParseNumbers(string text)
    {
        List<double> list = new List<double>();
        string[] parts = text.Split(new char[] { ' ', ',', ';', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string p in parts)
        {
            double value;
            if (!double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                throw new ArgumentException("'" + p + "' is not a number.");
            list.Add(value);
        }
        return list;
    }

    // ---------- Poisson inter-arrival times ----------
    // Cumulative probabilities for 0, 1, 2, ... (rounded to 4 decimals, like the class tables)
    static List<double> PoissonTable(double mean)
    {
        List<double> cum = new List<double>();
        double p = Math.Exp(-mean);   // P(0)
        double total = 0;

        for (int x = 0; x < 500; x++)
        {
            if (x > 0) p = p * mean / x;    // P(x) = P(x-1) * mean / x
            total += p;
            cum.Add(Math.Round(total, 4));
            if (cum[x] >= 1.0) break;
        }
        return cum;
    }

    // Look up the random number in the table: first x whose cumulative probability covers it
    static int PoissonValue(List<double> cum, double r)
    {
        int x = 0;
        while (x < cum.Count - 1 && r > cum[x])
            x++;
        return x;
    }

    // ---------- service time ----------
    static int ServiceTime(Settings s, double r)
    {
        double t;
        if (s.Service == ServiceType.Exponential)
            t = -s.ServiceMean * Math.Log(r);               // -mean * ln(R)
        else
            t = s.ServiceMin + (s.ServiceMax - s.ServiceMin) * r;   // a + (b - a) * R

        int minutes = (int)Math.Round(t, MidpointRounding.AwayFromZero);
        if (minutes < 1) minutes = 1;                       // a customer needs at least 1 minute
        return minutes;
    }

    // ---------- build the customer list ----------
    static List<Customer> MakeCustomers(Settings s, List<double> cum, Random rng)
    {
        int n = s.Customers;

        int arrivalsNeeded = s.FirstAtZero ? n - 1 : n;
        List<double> arrivalRandoms = GetRandoms(s.ManualRandoms, s.ArrivalRandoms, arrivalsNeeded, rng, "arrival");
        List<double> serviceRandoms = GetRandoms(s.ManualRandoms, s.ServiceRandoms, n, rng, "service");

        // priorities (only used by the priority queue). Drawn after the arrival and
        // service numbers so the same seed still produces the same times.
        List<int> priorities = new List<int>();
        if (s.UsePriority)
        {
            if (s.GeneratePriorities)
            {
                for (int i = 0; i < n; i++)
                    priorities.Add(rng.Next(s.PriorityMin, s.PriorityMax + 1));
            }
            else
            {
                foreach (double p in ParseNumbers(s.Priorities))
                {
                    if (p < 1 || p != Math.Floor(p))
                        throw new ArgumentException("Priorities must be whole numbers, 1 or higher (1 = highest).");
                    priorities.Add((int)p);
                }
                if (priorities.Count < n)
                    throw new ArgumentException("Please enter one priority for each customer (you entered " + priorities.Count + ").");
            }
        }

        List<Customer> customers = new List<Customer>();
        int clock = 0;
        int next = 0;   // which arrival random number is next

        for (int i = 0; i < n; i++)
        {
            Customer c = new Customer();
            c.Id = i + 1;

            if (i == 0 && s.FirstAtZero)
            {
                c.InterArrival = 0;
            }
            else
            {
                c.RandomArrival = arrivalRandoms[next];
                next++;
                c.InterArrival = PoissonValue(cum, c.RandomArrival);
            }
            clock += c.InterArrival;
            c.Arrival = clock;

            c.RandomService = serviceRandoms[i];
            c.Service = ServiceTime(s, c.RandomService);
            c.Remaining = c.Service;

            if (s.UsePriority) c.Priority = priorities[i];
            customers.Add(c);
        }
        return customers;
    }

    // ---------- the clock: one minute at a time ----------
    static void RunClock(Settings s, List<Customer> customers, List<Segment> segments)
    {
        Customer?[] onServer = new Customer?[s.Servers];   // who is on each server (null = idle)
        List<Customer> waiting = new List<Customer>();
        int finished = 0;
        int t = 0;

        while (finished < customers.Count)
        {
            // 1. customers arriving now join the waiting line
            foreach (Customer c in customers)
                if (c.Arrival == t) waiting.Add(c);

            // 2. every idle server takes the best waiting customer
            for (int k = 0; k < s.Servers; k++)
            {
                if (onServer[k] == null && waiting.Count > 0)
                {
                    Customer best = PickBest(waiting, s.UsePriority);
                    waiting.Remove(best);
                    onServer[k] = best;
                }
            }

            // 3. preemption: a waiting customer with a strictly better priority
            //    replaces the worst customer being served (that one goes back to waiting)
            if (s.UsePriority && s.Preemptive)
            {
                while (waiting.Count > 0)
                {
                    Customer best = PickBest(waiting, true);
                    int worst = WorstServer(onServer);

                    if (onServer[worst]!.Priority <= best.Priority) break;

                    waiting.Add(onServer[worst]!);
                    waiting.Remove(best);
                    onServer[worst] = best;
                }
            }

            // 4. every busy server works for one minute
            for (int k = 0; k < s.Servers; k++)
            {
                Customer? c = onServer[k];
                if (c == null) continue;

                if (c.Start < 0) c.Start = t;          // first time on a server
                AddSegment(segments, k + 1, c, t);
                c.Remaining--;

                if (c.Remaining == 0)
                {
                    c.End = t + 1;
                    onServer[k] = null;
                    finished++;
                }
            }
            t++;
        }
    }

    // Is customer a better than customer b? (priority first if used, then earlier arrival)
    static bool IsBetter(Customer a, Customer b, bool usePriority)
    {
        if (usePriority && a.Priority != b.Priority) return a.Priority < b.Priority;
        if (a.Arrival != b.Arrival) return a.Arrival < b.Arrival;
        return a.Id < b.Id;
    }

    static Customer PickBest(List<Customer> list, bool usePriority)
    {
        Customer best = list[0];
        foreach (Customer c in list)
            if (IsBetter(c, best, usePriority)) best = c;
        return best;
    }

    // The server currently serving the least important customer
    static int WorstServer(Customer?[] onServer)
    {
        int worst = 0;
        for (int k = 1; k < onServer.Length; k++)
            if (IsBetter(onServer[worst]!, onServer[k]!, true)) worst = k;
        return worst;
    }

    // Add one minute to the Gantt chart (extend the last block if it is the same customer)
    static void AddSegment(List<Segment> segments, int server, Customer c, int t)
    {
        for (int i = segments.Count - 1; i >= 0; i--)
        {
            if (segments[i].Server == server)
            {
                if (segments[i].CustomerId == c.Id && segments[i].End == t)
                {
                    segments[i].End = t + 1;
                    return;
                }
                break;
            }
        }

        Segment g = new Segment();
        g.Server = server;
        g.CustomerId = c.Id;
        g.Priority = c.Priority;
        g.Start = t;
        g.End = t + 1;
        segments.Add(g);
    }

    // ---------- performance measures ----------
    static Report MakeReport(Settings s, List<Customer> customers, List<Segment> segments)
    {
        Report r = new Report();
        int n = customers.Count;

        double interSum = 0, serviceSum = 0, turnSum = 0, waitSum = 0, respSum = 0;
        int waited = 0, totalTime = 0;

        foreach (Customer c in customers)
        {
            interSum += c.InterArrival;
            serviceSum += c.Service;
            turnSum += c.Turnaround;
            waitSum += c.Wait;
            respSum += c.Response;
            if (c.Wait > 0) waited++;
            if (c.End > totalTime) totalTime = c.End;
        }

        r.TotalTime = totalTime;
        r.AvgInterArrival = interSum / n;
        r.AvgService = serviceSum / n;
        r.AvgTurnaround = turnSum / n;
        r.AvgWait = waitSum / n;
        r.AvgResponse = respSum / n;
        r.ProbWait = (double)waited / n;
        r.AvgQueueLength = waitSum / totalTime;
        r.Utilization = serviceSum / (s.Servers * totalTime);

        r.ServerUtilization = new double[s.Servers];
        foreach (Segment g in segments)
            r.ServerUtilization[g.Server - 1] += g.End - g.Start;
        for (int k = 0; k < s.Servers; k++)
            r.ServerUtilization[k] /= totalTime;

        // priority-wise averages
        if (s.UsePriority)
        {
            List<int> levels = new List<int>();
            foreach (Customer c in customers)
                if (!levels.Contains(c.Priority)) levels.Add(c.Priority);
            levels.Sort();

            foreach (int level in levels)
            {
                PriorityRow row = new PriorityRow();
                row.Priority = level;

                foreach (Customer c in customers)
                {
                    if (c.Priority != level) continue;
                    row.Count++;
                    row.AvgTurnaround += c.Turnaround;   // sums for now, divided below
                    row.AvgWait += c.Wait;
                    row.AvgResponse += c.Response;
                    row.AvgService += c.Service;
                }
                row.AvgTurnaround /= row.Count;
                row.AvgWait /= row.Count;
                row.AvgResponse /= row.Count;
                row.AvgService /= row.Count;
                r.ByPriority.Add(row);
            }
        }
        return r;
    }
}
