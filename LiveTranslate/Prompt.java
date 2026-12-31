package local.live.translate;

final class Prompt {
    static String prompt(String lang,String source,String previous,String translation) {
        String instruction="Translate the following text from "+lang+" into Chinese";
        String body=instruction+". Note that you should only output the translated result without any additional explanation:\n\n"+source;
        if(!translation.isEmpty()) {
            body="[Background Information]\nPrevious version of the current source:\n"+previous+
                "\n\nPrevious translation of the current source:\n"+translation+
                "\nWhen the source meaning has not changed, preserve the still-correct prefix of the previous translation whenever possible. When content is added or corrected, accuracy and completeness take priority.\n\nPlease "+
                instruction.replace("Translate","translate")+", taking the provided background information into consideration.\n\n[Source Text]\n"+source;
        }
        return "<｜hy_begin▁of▁sentence｜><｜hy_User｜>"+body+"<｜hy_Assistant｜>";
    }

}
