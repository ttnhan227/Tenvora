import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { ContextualAiBar } from "@/components/assistant/ContextualAiBar";
import { LanguageProvider } from "@/contexts/LanguageContext";

describe("Contextual AI bar", () => {
  it("offers customer-aware actions, exposes an accessible landmark, and sends the selected prompt", () => {
    const onPrompt = vi.fn();
    render(<ContextualAiBar pathname="/customers" onPrompt={onPrompt} />);

    const region = screen.getByRole("region", { name: "AI copilot for customers" });
    expect(region).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "AI copilot for customers" })).toBeInTheDocument();

    const promptButton = screen.getByRole("button", { name: /Who owes us money/i });
    expect(promptButton).toHaveClass("min-h-11");
    fireEvent.click(promptButton);

    expect(onPrompt).toHaveBeenCalledWith("Who owes us money?");
  });

  it("renders localized copy for non-English/Vietnamese workspace languages", () => {
    const onPrompt = vi.fn();
    render(
      <LanguageProvider fixedLanguage="es">
        <ContextualAiBar pathname="/sales" onPrompt={onPrompt} />
      </LanguageProvider>,
    );

    expect(screen.getByRole("heading", { name: "Copiloto de IA para ventas" })).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: /Ayúdame a registrar una venta/i }));
    expect(onPrompt).toHaveBeenCalledWith("Ayúdame a registrar una venta");
  });

  it("does not add an assistant banner to settings", () => {
    const { container } = render(
      <ContextualAiBar pathname="/settings" onPrompt={vi.fn()} />,
    );

    expect(container).toBeEmptyDOMElement();
  });
});
