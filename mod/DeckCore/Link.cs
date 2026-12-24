using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace DeckCore;

/// <summary>
/// Keeps one connection to DroidDeck on 127.0.0.1, sending the token it gave this launch as the first line. All socket
/// work happens on background threads; the game's thread only queues lines.
/// </summary>
internal sealed class Link
{
    readonly int _port;
    readonly string _token;
    volatile BlockingCollection<string> _out;
    int _generation;

    public readonly ConcurrentQueue<string> Commands = new ConcurrentQueue<string>();
    public bool Connected => _out != null;
    /// <summary>Goes up with every new connection, so the game's thread knows to send everything again.</summary>
    public int Generation => Volatile.Read(ref _generation);

    public Link(int port, string token)
    {
        _port = port;
        _token = token;
        new Thread(Run) { IsBackground = true, Name = "Deck link" }.Start();
    }

    public void Send(string line)
    {
        try { _out?.Add(line); }
        catch (InvalidOperationException) { }   // the connection closed in between
    }

    void Run()
    {
        while (true)
        {
            try { Serve(); }
            catch (Exception e) when (e is SocketException or IOException or ObjectDisposedException) { }
            catch (Exception e) { Deck.Warn("link", "Link: " + e.Message); }
            Thread.Sleep(2000);
        }
    }

    void Serve()
    {
        using var client = new TcpClient { NoDelay = true };
        client.Connect("127.0.0.1", _port);
        using var stream = client.GetStream();
        var writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
        writer.WriteLine(_token);

        var queue = new BlockingCollection<string>();
        var sender = new Thread(() =>
        {
            try { foreach (var line in queue.GetConsumingEnumerable()) writer.WriteLine(line); }
            catch { client.Close(); }
        }) { IsBackground = true, Name = "Deck send" };
        sender.Start();
        while (Commands.TryDequeue(out _)) { }
        _out = queue;
        Interlocked.Increment(ref _generation);
        try
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string line;
            while ((line = reader.ReadLine()) != null) if (line.Length < 200) Commands.Enqueue(line);
        }
        finally
        {
            _out = null;
            queue.CompleteAdding();
        }
    }
}
