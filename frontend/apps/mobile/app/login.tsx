import { useState } from "react";
import { ActivityIndicator, Pressable, StyleSheet, Text, TextInput, View } from "react-native";
import { Stack } from "expo-router";
import { errorMessage, type AuthResponse } from "@smartrep/shared";
import { api, getDeviceId, platform, saveSession } from "../src/session";

/** شاشة الدخول للمندوب: بسيطة وبأزرار كبيرة لتناسب الاستخدام الميداني. */
export default function LoginScreen() {
  const [userName, setUserName] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const onLogin = async () => {
    if (!userName.trim() || !password) {
      setError("أدخل اسم المستخدم وكلمة المرور.");
      return;
    }

    setBusy(true);
    setError(null);
    try {
      const auth = await api.post<AuthResponse>("/api/v1/auth/login", {
        userName: userName.trim(),
        password,
        deviceId: await getDeviceId(),
        deviceName: platform,
        platform,
      });
      await saveSession(auth);
    } catch (e) {
      // يشمل رسالة «الجهاز بانتظار اعتماد المسؤول» إن كانت السياسة مفعّلة
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  };

  return (
    <View style={styles.container}>
      <Stack.Screen options={{ title: "تسجيل الدخول" }} />
      <Text style={styles.title}>SmartRep</Text>
      <Text style={styles.subtitle}>تطبيق المندوب</Text>

      {error && <Text style={styles.error}>{error}</Text>}

      <TextInput
        style={styles.input}
        placeholder="اسم المستخدم"
        autoCapitalize="none"
        autoCorrect={false}
        value={userName}
        onChangeText={setUserName}
      />
      <TextInput
        style={styles.input}
        placeholder="كلمة المرور"
        secureTextEntry
        value={password}
        onChangeText={setPassword}
      />

      <Pressable style={[styles.button, busy && styles.buttonDisabled]} onPress={onLogin} disabled={busy}>
        {busy ? <ActivityIndicator color="#fff" /> : <Text style={styles.buttonText}>دخول</Text>}
      </Pressable>
    </View>
  );
}

const styles = StyleSheet.create({
  container: { flex: 1, justifyContent: "center", padding: 24, gap: 12, backgroundColor: "#f8fafc" },
  title: { fontSize: 32, fontWeight: "700", textAlign: "center", color: "#1e40af" },
  subtitle: { fontSize: 16, textAlign: "center", color: "#64748b", marginBottom: 16 },
  error: { backgroundColor: "#fef2f2", color: "#b91c1c", padding: 12, borderRadius: 10 },
  input: { backgroundColor: "#fff", borderWidth: 1, borderColor: "#cbd5e1", borderRadius: 12, padding: 14, fontSize: 16 },
  button: { backgroundColor: "#1d4ed8", borderRadius: 12, paddingVertical: 16, alignItems: "center", marginTop: 8 },
  buttonDisabled: { opacity: 0.6 },
  buttonText: { color: "#fff", fontSize: 18, fontWeight: "600" },
});
