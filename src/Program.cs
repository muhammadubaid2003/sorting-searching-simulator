using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace SortSearchSimulator
{
    // The JSON sent by the web page. Each request uses only the fields it needs.
    public class ApiRequest
    {
        public int size { get; set; }
        public int[] list { get; set; }
        public int target { get; set; }
        public string algorithm { get; set; }
        public long sortOperations { get; set; }
    }

    public static class Program
    {
        private const int DefaultPort = 5080;
        private const int MaxBodyChars = 200000;   // enough for 10,000 numbers
        private static string webFolder;

        // Only these files can be requested.
        private static readonly Dictionary<string, string[]> Pages = new Dictionary<string, string[]>
        {
            { "/", new[] { "index.html", "text/html; charset=utf-8" } },
            { "/style.css", new[] { "style.css", "text/css; charset=utf-8" } },
            { "/app.js", new[] { "app.js", "text/javascript; charset=utf-8" } }
        };

        public static int Main(string[] args)
        {
            if (Array.IndexOf(args, "--test") >= 0) return SelfTest.Run();

            bool openBrowser = Array.IndexOf(args, "--no-browser") < 0;
            webFolder = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "web"));

            // "localhost" means other computers cannot connect.
            string url = "http://localhost:" + DefaultPort + "/";
            HttpListener listener = new HttpListener();
            listener.Prefixes.Add(url);
            try
            {
                listener.Start();
            }
            catch (HttpListenerException error)
            {
                Console.WriteLine("Could not start on " + url);
                Console.WriteLine("The app may already be running. Details: " + error.Message);
                return 1;
            }

            Console.WriteLine("Sorting and Searching Simulator is running.");
            Console.WriteLine("Open: " + url);
            Console.WriteLine("Close this window or press Ctrl+C to stop.");
            if (openBrowser)
            {
                try { Process.Start(url); }
                catch (Exception) { Console.WriteLine("Open the address above in your browser."); }
            }

            // Requests run one at a time, so they cannot affect each other's timings.
            while (true)
            {
                HttpListenerContext context = listener.GetContext();
                try
                {
                    Handle(context);
                }
                catch (Exception error)
                {
                    // For example, the browser closed the connection before the reply was sent.
                    Console.WriteLine("Request failed: " + error.Message);
                    context.Response.Abort();
                }
            }
        }

        private static void Handle(HttpListenerContext context)
        {
            string path = context.Request.Url.AbsolutePath;
            string method = context.Request.HttpMethod;

            if (path.StartsWith("/api/"))
            {
                HandleApi(context, path, method);
                return;
            }

            string[] page;
            if (method == "GET" && Pages.TryGetValue(path, out page))
                Send(context, 200, page[1], File.ReadAllBytes(Path.Combine(webFolder, page[0])));
            else
                Send(context, 404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Not found"));
        }

        private static void HandleApi(HttpListenerContext context, string path, string method)
        {
            if (method == "GET" && path == "/api/algorithms")
            {
                SendJson(context, 200, Analysis.Algorithms);
                return;
            }
            if (method != "POST")
            {
                SendError(context, 404, "Not found.");
                return;
            }

            ApiRequest request;
            try
            {
                request = ReadRequest(context.Request);
            }
            catch (Exception)
            {
                SendError(context, 400, "The request was not valid. Use whole numbers only.");
                return;
            }

            object result;
            try
            {
                switch (path)
                {
                    case "/api/generate":
                        result = Analysis.Generate(request.size);
                        break;
                    case "/api/linear-search":
                        result = Analysis.LinearSearch(request.list, request.target);
                        break;
                    case "/api/sort":
                        result = Analysis.Sort(request.list, request.algorithm);
                        break;
                    case "/api/binary-search":
                        result = Analysis.BinarySearch(request.list, request.target, request.sortOperations);
                        break;
                    default:
                        SendError(context, 404, "Not found.");
                        return;
                }
            }
            catch (ArgumentException error)
            {
                SendError(context, 400, error.Message);
                return;
            }
            SendJson(context, 200, result);
        }

        private static ApiRequest ReadRequest(HttpListenerRequest request)
        {
            char[] buffer = new char[MaxBodyChars + 1];
            int length;
            using (StreamReader reader = new StreamReader(request.InputStream, Encoding.UTF8))
                length = reader.ReadBlock(buffer, 0, buffer.Length);
            if (length > MaxBodyChars) throw new InvalidDataException("Request too large.");

            ApiRequest result = Json().Deserialize<ApiRequest>(new string(buffer, 0, length));
            if (result == null) throw new InvalidDataException("Empty request.");
            return result;
        }

        private static JavaScriptSerializer Json()
        {
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        }

        private static void SendError(HttpListenerContext context, int status, string message)
        {
            SendJson(context, status, new { error = message });
        }

        private static void SendJson(HttpListenerContext context, int status, object value)
        {
            Send(context, status, "application/json; charset=utf-8",
                Encoding.UTF8.GetBytes(Json().Serialize(value)));
        }

        private static void Send(HttpListenerContext context, int status, string contentType, byte[] body)
        {
            HttpListenerResponse response = context.Response;
            response.StatusCode = status;
            response.ContentType = contentType;
            response.Headers["Cache-Control"] = "no-store";
            response.ContentLength64 = body.Length;
            response.OutputStream.Write(body, 0, body.Length);
            response.Close();
        }
    }
}
