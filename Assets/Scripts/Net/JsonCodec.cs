using System;
using UnityEngine;

namespace Mafia.Net
{
    /// <summary>Small wrapper around Unity's JsonUtility for the double-encoded envelope format.</summary>
    public static class JsonCodec
    {
        public static string Wrap<T>(string type, T payload, string requestId = null)
        {
            string payloadJson = payload == null ? "{}" : JsonUtility.ToJson(payload);
            return WrapRaw(type, payloadJson, requestId);
        }

        public static string WrapRaw(string type, string payloadJson, string requestId = null)
        {
            var env = new Envelope
            {
                type = type,
                rid = requestId,
                data = string.IsNullOrEmpty(payloadJson) ? "{}" : payloadJson
            };
            return JsonUtility.ToJson(env);
        }

        public static Envelope ParseEnvelope(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                Envelope env = JsonUtility.FromJson<Envelope>(json);
                if (env == null || string.IsNullOrEmpty(env.type)) return null;
                return env;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static T Unwrap<T>(Envelope env) where T : class
        {
            if (env == null || string.IsNullOrEmpty(env.data)) return null;
            try
            {
                return JsonUtility.FromJson<T>(env.data);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
