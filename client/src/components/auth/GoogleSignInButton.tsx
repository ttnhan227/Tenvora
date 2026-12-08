import { useEffect, useRef } from "react";

import { useLanguage } from "@/contexts/LanguageContext";
import { GOOGLE_CLIENT_ID } from "@/lib/googleAuthConfig";

export type GoogleCredentialResponse = { credential: string };

declare global {
  interface Window {
    google?: {
      accounts: {
        id: {
          initialize: (options: {
            client_id: string;
            callback: (response: GoogleCredentialResponse) => void;
          }) => void;
          renderButton: (
            element: HTMLElement,
            options: Record<string, string | number>,
          ) => void;
        };
      };
    };
  }
}

export interface GoogleSignInButtonProps {
  disabled?: boolean;
  onCredential: (credential: string) => void;
  onError: (message: string) => void;
  text?: "signin_with" | "signup_with" | "continue_with";
}

export function GoogleSignInButton({
  disabled = false,
  onCredential,
  onError,
  text = "continue_with",
}: GoogleSignInButtonProps) {
  const { language, t } = useLanguage();
  const buttonRef = useRef<HTMLDivElement>(null);
  const onCredentialRef = useRef(onCredential);
  const onErrorRef = useRef(onError);
  const initializedRef = useRef(false);

  const googleLocale = language === "pt-BR" ? "pt_BR" : language || "en";
  const loadErrorMessage = t(
    "auth.googleLoadError",
    "Google sign-in could not be loaded. Check your connection.",
  );
  const loadErrorRef = useRef(loadErrorMessage);

  useEffect(() => {
    onCredentialRef.current = onCredential;
    onErrorRef.current = onError;
    loadErrorRef.current = loadErrorMessage;
  });

  useEffect(() => {
    if (!GOOGLE_CLIENT_ID || disabled) return;
    let cancelled = false;

    const render = () => {
      if (cancelled || !buttonRef.current || !window.google) return;
      if (!initializedRef.current) {
        window.google.accounts.id.initialize({
          client_id: GOOGLE_CLIENT_ID,
          callback: (response) => onCredentialRef.current(response.credential),
        });
        initializedRef.current = true;
      }
      buttonRef.current.replaceChildren();
      const containerWidth = buttonRef.current.clientWidth || Math.max(200, window.innerWidth - 80);
      window.google.accounts.id.renderButton(buttonRef.current, {
        type: "standard",
        theme: "outline",
        size: "large",
        text,
        locale: googleLocale,
        shape: "rectangular",
        width: Math.max(200, Math.min(360, Math.floor(containerWidth))),
      });
    };

    const existing = document.querySelector<HTMLScriptElement>(
      'script[src^="https://accounts.google.com/gsi/client"]',
    );
    if (existing) {
      if (window.google) render();
      else existing.addEventListener("load", render, { once: true });
      return () => {
        cancelled = true;
        existing.removeEventListener("load", render);
      };
    }

    const script = document.createElement("script");
    script.src = `https://accounts.google.com/gsi/client?hl=${encodeURIComponent(googleLocale)}`;
    script.async = true;
    script.defer = true;
    script.onload = render;
    script.onerror = () => onErrorRef.current(loadErrorRef.current);
    document.head.appendChild(script);

    return () => {
      cancelled = true;
    };
  }, [disabled, text, googleLocale]);

  if (!GOOGLE_CLIENT_ID) return null;

  return (
    <div
      className={`w-full max-w-full overflow-hidden flex justify-center ${disabled ? "opacity-50 pointer-events-none" : ""}`}
      ref={buttonRef}
      aria-label={t("auth.continueWithGoogle", "Continue with Google")}
    />
  );
}
