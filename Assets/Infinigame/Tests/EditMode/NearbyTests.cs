using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using Infinigame.Core;
using NUnit.Framework;

namespace Infinigame.Tests
{
    public class NearbyTests
    {
        [Test]
        public void FourSeatsDeliverOrderedMessagesAndReleaseDisconnectedPlaces()
        {
            using var host = new NearbyLink();
            host.Open(0);
            var clients = new List<NearbyLink>();
            var received = new List<string>();
            host.Message += (seat, text) => { received.Add(text); host.Send(seat, text); };
            try
            {
                for (int i = 1; i <= 4; i++)
                {
                    var client = new NearbyLink();
                    clients.Add(client);
                    client.Join(IPAddress.Loopback.ToString(), host.Port);
                    Wait(() => client.Connected || client.Error != null);
                }
                void Wait(Func<bool> done)
                {
                    Assert.IsTrue(SpinWait.SpinUntil(() => {
                        host.Poll();
                        foreach (var client in clients) client.Poll();
                        return done();
                    }, 5000));
                }
                Wait(() => host.Count == 3 && clients.TrueForAll(c => c.Connected || c.Error != null));
                Assert.AreEqual("Expedition is full", clients[3].Error);
                var echoes = new List<string>();
                clients[0].Message += (_, text) => echoes.Add(text);
                clients[0].Send(0, "first");
                clients[0].Send(0, "another\nline");
                Wait(() => echoes.Count == 2);
                CollectionAssert.AreEqual(new[] { "first", "another\nline" }, echoes);
                clients[1].Dispose();
                Wait(() => host.Count == 2);
                clients[3].Join("127.0.0.1", host.Port);
                Wait(() => clients[3].Connected && host.Count == 3);
            }
            finally { foreach (var client in clients) client.Dispose(); }
        }
    }
}
