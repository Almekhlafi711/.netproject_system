import { useEffect, useState } from "react";
import { Pressable, StyleSheet, Text, View } from "react-native";
import { Stack } from "expo-router";
import type { UserProfile } from "@smartrep/shared";
import { api, logout } from "../src/session";

/**
 * الشاشة الرئيسية للمندوب (نسخة مبدئية).
 * في المرحلة الثانية تصبح «يومي»: خطة السير، بدء الرحلة، الزيارات، والأهداف.
 */
export default function HomeScreen() {
  const [user, setUser] = useState<UserProfile | null>(null);

  useEffect(() => {
    api.get<UserProfile>("/api/v1/auth/me").then(setUser).catch(() => undefined);
  }, []);

  return (
    <View style={styles.container}>
      <Stack.Screen options={{ title: "يومي" }} />
      <Text style={styles.greeting}>مرحباً {user?.fullName ?? ""}</Text>
      <Text style={styles.note}>خطة اليوم والرحلة والزيارات — المرحلة الثانية</Text>
      <Pressable style={styles.logout} onPress={logout}>
        <Text style={styles.logoutText}>تسجيل الخروج</Text>
      </Pressable>
    </View>
  );
}

const styles = StyleSheet.create({
  container: { flex: 1, padding: 24, gap: 16, backgroundColor: "#f8fafc" },
  greeting: { fontSize: 22, fontWeight: "700" },
  note: { color: "#64748b" },
  logout: { marginTop: "auto", padding: 14, borderRadius: 12, borderWidth: 1, borderColor: "#cbd5e1", alignItems: "center" },
  logoutText: { color: "#334155", fontSize: 16 },
});
